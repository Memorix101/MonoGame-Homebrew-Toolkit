////////////////////////////////////////////////////////////////////////////
//
// IL2C - A translator for ECMA-335 CIL/MSIL to C language.
// Copyright (c) Kouji Matsui (@kozy_kekyo, @kekyo@mastodon.cloud)
//
// Licensed under Apache-v2: https://opensource.org/licenses/Apache-2.0
//
////////////////////////////////////////////////////////////////////////////

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

using Mono.Cecil.Cil;

using IL2C.Metadata;

namespace IL2C.Translators
{
    public sealed class JoinEdge
    {
        public readonly string TargetLabel;
        public readonly ILocalVariableInformation[] Source;
        public readonly ILocalVariableInformation[] Target;

        public JoinEdge(string targetLabel, ILocalVariableInformation[] source, ILocalVariableInformation[] target)
        {
            TargetLabel = targetLabel;
            Source = source;
            Target = target;
        }

        public bool NeedsCopies => !Source.SequenceEqual(Target);
    }

    internal sealed class DecodeContext
    {
        #region Private types
        private sealed class StackInformationHolder
        {
            private readonly List<ILocalVariableInformation> typedStackInformation;
            private readonly int stackPointer;
            private int selectedStackInformation = -1;

            private StackInformationHolder(
                int stackPointer, List<ILocalVariableInformation> typedStackInformation)
            {
                this.stackPointer = stackPointer;
                this.typedStackInformation = typedStackInformation;
            }

            public StackInformationHolder(int stackPointer)
                : this(stackPointer, new List<ILocalVariableInformation>())
            {
            }

            public ILocalVariableInformation GetOrAdd(ITypeInformation targetType, IMethodInformation method, object hintInformation)
            {
                // MonoGame Homebrew Toolkit (fix 65): the hint is part of the slot (ldtoken of array
                //   initializers): a reused slot kept the first hint, so later initializers in the
                //   method lost their element type and were written as bytes.
                var index = typedStackInformation.
                    FindIndex(si => si.TargetType == targetType && object.Equals(si.HintInformation, hintInformation));
                if (index >= 0)
                {
                    selectedStackInformation = index;
                    return typedStackInformation[index];
                }

                var symbolName = string.Format(
                    "stack{0}_{1}__",
                    stackPointer,
                    typedStackInformation.Count);

                selectedStackInformation = typedStackInformation.Count;
                var stackInformation = new LocalVariableInformation(
                    method,
                    stackPointer,
                    symbolName,
                    targetType,
                    hintInformation);
                typedStackInformation.Add(stackInformation);

                return stackInformation;
            }

            public ILocalVariableInformation GetCurrent()
            {
                Debug.Assert(selectedStackInformation >= 0);
                Debug.Assert(typedStackInformation.Any());

                return typedStackInformation[selectedStackInformation];
            }

            public IEnumerable<ILocalVariableInformation> ExtractStacks() => typedStackInformation;

            public override string ToString() =>
                string.Format("[{0}]", string.Join(", ", typedStackInformation.Select(si => si.TargetType.FriendlyName)));
        }

        private struct StackSnapshot
        {
            public readonly int Offset;
            public readonly ILocalVariableInformation[] StackInformations;

            public StackSnapshot(
                int offset,
                int stackInformationsPosition,
                IEnumerable<StackInformationHolder> stackInformationHolders)
            {
                this.Offset = offset;
                this.StackInformations = stackInformationHolders.
                    Take(stackInformationsPosition).
                    Select(stackInformationList => stackInformationList.GetCurrent()).
                    ToArray();
            }
        }
        #endregion

        #region Fields
        public readonly IMethodInformation Method;
        public readonly IPrepareContext PrepareContext;

        private int nextOffset = -1;
        private ICodeInformation currentCode;
        private ICodeInformation prefixCode;

        private int decodingPathNumber = 0;
        private readonly Dictionary<int, StackSnapshot> stackSnapshortsAtOffset =
            new Dictionary<int, StackSnapshot>();

        private readonly List<StackInformationHolder> stackList =
            new List<StackInformationHolder>();
        private int stackPointer = -1;
        private readonly Dictionary<int, string> labelNames = 
            new Dictionary<int, string>();
        private readonly Dictionary<int, ILocalVariableInformation> catchVariables = 
            new Dictionary<int, ILocalVariableInformation>();
        private readonly Dictionary<int, (HashSet<int> fromOffsets, int continuationIndex)> leaveContinuationsByTarget =
            new Dictionary<int, (HashSet<int> fromOffsets, int continuationIndex)>();
        // MonoGame Homebrew Toolkit (fix 40): the evaluation stack at a join point. Each stack slot has
        // one C variable per type, so a path that reaches an already decoded instruction with
        // other types (int32 1 on one path, a bool from a call on the other) must copy its
        // values into the variables the instruction was decoded with. Branches get a
        // placeholder label that the writer turns into "{ copies; goto label; }", fall-throughs
        // get the copies after their last instruction.
        public const string EdgeMark = "\u0001E";
        private readonly List<(int target, ILocalVariableInformation[] source)> edges =
            new List<(int, ILocalVariableInformation[])>();
        private readonly Dictionary<int, (ILocalVariableInformation[] source, int target)> fallthroughs =
            new Dictionary<int, (ILocalVariableInformation[], int)>();
        private bool pathJustStarted;

        private readonly Queue<StackSnapshot> pathRemains =
            new Queue<StackSnapshot>();
        #endregion

        public DecodeContext(
            IMethodInformation method,
            IPrepareContext prepareContext)
        {
            Debug.Assert(method.HasBody && (method.CodeStream.Count >= 1));

            this.Method = method;
            this.PrepareContext = prepareContext;

            // First valid process is TryDequeueNextPath.
            this.pathRemains.Enqueue(new StackSnapshot(0, 0, new StackInformationHolder[0]));

            // Add exception handler paths.
            if (method.CodeStream.ExceptionHandlers.Any(eh => eh.CatchHandlers.Any()))
            {
                var stackInformation = new StackInformationHolder(0);
                stackList.Add(stackInformation);

                foreach (var eh in method.CodeStream.ExceptionHandlers)
                {
                    foreach (var ech in eh.CatchHandlers)
                    {
                        // TODO: stack position rarely cause mismatched by very cleverly IL code.
                        //   If already pushed some values before try block, the stackpointer progressed.
                        //   (marked ???)
                        switch (ech.CatchHandlerType)
                        {
                            case ExceptionCatchHandlerTypes.Catch:
                                var variable = stackInformation.GetOrAdd(ech.CatchType, method, null);
                                catchVariables.Add(ech.CatchStart, variable);

                                this.pathRemains.Enqueue(new StackSnapshot(
                                    ech.CatchStart, 1 /* ??? */, stackList));
                                break;

                            case ExceptionCatchHandlerTypes.Finally:
                                // Finally block doesn't need any argument.
                                this.pathRemains.Enqueue(new StackSnapshot(
                                    ech.CatchStart, 0 /* ??? */, stackList));
                                break;
                        }
                    }
                }
            }
        }

        #region Instruction
        public bool MoveNext()
        {
            // Finish if current position already decoded.
            if (stackSnapshortsAtOffset.TryGetValue(nextOffset, out var stackSnapshot))
            {
                // Falling through into code decoded on another path.
                if (!pathJustStarted && currentCode != null)
                {
                    var here = new StackSnapshot(nextOffset, stackPointer, stackList);
                    if (!here.StackInformations.SequenceEqual(stackSnapshot.StackInformations))
                        fallthroughs[currentCode.Offset] = (here.StackInformations, nextOffset);
                }
                currentCode = null;
                prefixCode = null;
                return false;
            }

            pathJustStarted = false;
            stackSnapshot = new StackSnapshot(nextOffset, stackPointer, stackList);
            stackSnapshortsAtOffset.Add(nextOffset, stackSnapshot);

            if (this.Method.CodeStream.TryGetValue(nextOffset, out var codeInformation) == false)
            {
                throw new InvalidProgramSequenceException(
                    "End of method body reached: Method={0}",
                    this.Method.FriendlyName);
            }

            if (!object.ReferenceEquals(currentCode, prefixCode))
            {
                prefixCode = null;
            }

            currentCode = codeInformation;
            nextOffset = codeInformation.Offset + codeInformation.Size;

            return true;
        }

        public ICodeInformation CurrentCode => currentCode;
        public ICodeInformation PrefixCode => prefixCode;

        public int CalculateByRelativeOffset(int offsetValue)
        {
            return nextOffset + offsetValue;
        }

        public void SetOffset(int newOffset)
        {
            Debug.Assert(decodingPathNumber >= 1);
            Debug.Assert(stackList != null);
            Debug.Assert(stackPointer >= 0);

            if (this.Method.CodeStream.Contains(newOffset) == false)
            {
                throw new InvalidProgramSequenceException(
                    "Invalid branch target: Location={0}, Target={1}",
                    this.CurrentCode.RawLocation,
                    newOffset);
            }

            nextOffset = newOffset;
        }

        public void SetPrefixCode()
        {
            if ((prefixCode != null) || (currentCode.OpCode.OpCodeType != OpCodeType.Prefix))
            {
                throw new InvalidProgramSequenceException(
                    "Invalid prefix: Location={0}, Previous={1}, Current={2}",
                    this.CurrentCode.RawLocation,
                    prefixCode.OpCode,
                    currentCode.OpCode);
            }
            prefixCode = currentCode;
        }
        #endregion

        #region Stack
        public ILocalVariableInformation PushStack(ITypeInformation targetType, IMethodInformation method, object hintInformation = null)
        {
            Debug.Assert(decodingPathNumber >= 1);
            Debug.Assert(stackList != null);
            Debug.Assert(stackPointer >= 0);

            StackInformationHolder stackInformationHolder;
            if (stackPointer >= stackList.Count)
            {
                stackInformationHolder = new StackInformationHolder(stackPointer);
                stackList.Add(stackInformationHolder);
            }
            else
            {
                stackInformationHolder = stackList[stackPointer];
            }

            stackPointer++;

            return stackInformationHolder.GetOrAdd(targetType, method, hintInformation);
        }

        public ILocalVariableInformation PushStack(ITypeInformation targetType, object hintInformation = null)
        {
            Debug.Assert(decodingPathNumber >= 1);
            Debug.Assert(stackList != null);
            Debug.Assert(stackPointer >= 0);

            return this.PushStack(targetType, this.Method, hintInformation);
        }

        public ILocalVariableInformation PopStack()
        {
            Debug.Assert(decodingPathNumber >= 1);
            Debug.Assert(stackList != null);
            Debug.Assert(stackPointer >= 1);

            if (stackPointer <= 0)
            {
                throw new InvalidProgramSequenceException(
                    "Evaluation stack underflow: Method={0}, CurrentIndex={1}",
                    this.Method.FriendlyName,
                    nextOffset);
            }

            stackPointer--;
            return stackList[stackPointer].GetCurrent();
        }
        #endregion

        #region Path
        public int UniqueCodeBlockIndex { get; private set; }

        public int DecodingPathNumber => decodingPathNumber;

        public string EnqueueNewPath(int targetOffset)
        {
            Debug.Assert(decodingPathNumber >= 1);
            Debug.Assert(stackList != null);
            Debug.Assert(stackPointer >= 0);

            var snapshot = new StackSnapshot(targetOffset, stackPointer, stackList);
            pathRemains.Enqueue(snapshot);

            if (labelNames.TryGetValue(
                targetOffset, out var labelName) == false)
            {
                labelName = MetadataUtilities.GetLabelName(targetOffset);
                labelNames.Add(targetOffset, labelName);
            }

            edges.Add((targetOffset, snapshot.StackInformations));
            return EdgeMark + (edges.Count - 1) + "\u0001";
        }

        public int RegisterLeaveContinuation(int fromOffset, int targetOffset)
        {
            // This sample contains two from offset to one target offset.
            // The from offset holds with HashSet<int>.
            // <from>         <target>
            // IL_0014: leave IL_0065
            //            :
            //            :
            // IL_0033: leave IL_0065
            //            :
            //            :
            // IL_0065: ...

            if (!leaveContinuationsByTarget.TryGetValue(targetOffset, out var entry))
            {
                entry = (new HashSet<int> { fromOffset }, leaveContinuationsByTarget.Count);
                leaveContinuationsByTarget.Add(targetOffset, entry);
            }

            entry.fromOffsets.Add(fromOffset);
            return entry.continuationIndex;
        }

        public bool TryDequeueNextPath()
        {
            // Finish if remains path is empty.
            while (pathRemains.Count >= 1)
            {
                // Get queued branch target.
                var beforeBranchStackSnapshot = pathRemains.Dequeue();

                // If current position already decoded:
                if (stackSnapshortsAtOffset.TryGetValue(
                    beforeBranchStackSnapshot.Offset,
                    out var stackSnapshot))
                {
                    // Skip if stack information equals.
                    if (stackSnapshot.StackInformations.SequenceEqual(
                        beforeBranchStackSnapshot.StackInformations))
                    {
                        continue;
                    }

                    // Same but has to reinterpret code block:
                    //   It will interpret already through (but bit different) path,
                    //   these code blocks assigned at same IL offset.
                    //   IL2C has to split blocks by this unique code block index.
                    this.UniqueCodeBlockIndex++;
                }

                // Start next path.
                pathJustStarted = true;
                decodingPathNumber++;
                prefixCode = null;
                nextOffset = beforeBranchStackSnapshot.Offset;

                // Retreive stack informations.
                for (var index = 0;
                    index < beforeBranchStackSnapshot.StackInformations.Length;
                    index++)
                {
                    stackList[index].GetOrAdd(
                        beforeBranchStackSnapshot.StackInformations[index].TargetType,
                        this.Method,
                        beforeBranchStackSnapshot.StackInformations[index].HintInformation);
                }
                stackPointer = beforeBranchStackSnapshot.StackInformations.Length;

                return true;
            }

            nextOffset = -1;
            prefixCode = null;
            return false;
        }
        #endregion

        #region Extractors
        public IEnumerable<ILocalVariableInformation> ExtractStacks() =>
            stackList.SelectMany(stackInformations => stackInformations.ExtractStacks());

        public IReadOnlyDictionary<int, string> ExtractLabelNames() =>
            labelNames;

        // Branch edges: target label, the source's stack variables and the target's.
        public IReadOnlyList<JoinEdge> ExtractEdges() =>
            edges.Select(e => new JoinEdge(labelNames[e.target], e.source,
                stackSnapshortsAtOffset.TryGetValue(e.target, out var s) ? s.StackInformations : e.source)).ToArray();

        // Fall-throughs into code decoded with other stack variables: by the offset of the
        // last instruction before the join.
        public IReadOnlyDictionary<int, JoinEdge> ExtractFallthroughs() =>
            fallthroughs.ToDictionary(f => f.Key, f => new JoinEdge(
                labelNames.TryGetValue(f.Value.target, out var l) ? l : null,
                f.Value.source, stackSnapshortsAtOffset[f.Value.target].StackInformations));

        public IReadOnlyDictionary<int, ILocalVariableInformation> ExtractCatchVariables() =>
            catchVariables;

        public IReadOnlyDictionary<int, (ISet<int> fromOffsets, int targetOffset)> ExtractLeaveContinuations() =>
            leaveContinuationsByTarget.
                ToDictionary(entry => entry.Value.continuationIndex, entry => ((ISet<int>)entry.Value.fromOffsets, entry.Key));
        #endregion
    }
}
