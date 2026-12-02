// System.Text.RegularExpressions for the MonoGame Homebrew Toolkit: a backtracking matcher for the
// .NET regex subset games use (parsing level files, tokens, config lines).
//
// Supported: literals and escapes (\t \n \r \f \v \0 \xHH \uHHHH, escaped metacharacters),
// . ^ $ (Multiline, Singleline), \d \D \w \W \s \S \b \B, character classes [..] with ranges,
// negation and class escapes, alternation |, groups ( ) (?: ) (?<name> ) (?'name' ),
// lookahead (?= ) (?! ), backreferences \1..\9 \k<name>, quantifiers * + ? {n} {n,} {n,m}
// greedy and lazy, RegexOptions.IgnoreCase. Groups are numbered as in .NET (unnamed groups
// first, in the order of their "(", then the named ones). Replace understands $n ${n}
// ${name} $& $$; Split includes captured groups as .NET does.
// Not supported (NotSupportedException when the pattern is built): lookbehind, inline options,
// conditionals, balancing groups, atomic groups, possessive quantifiers, Unicode categories.
// \d, \w, \s and IgnoreCase follow .NET for ASCII and Latin-1.

using System.Collections;
using System.Collections.Generic;

namespace System.Text.RegularExpressions
{
    [Flags]
    public enum RegexOptions
    {
        None = 0,
        IgnoreCase = 1,
        Multiline = 2,
        ExplicitCapture = 4,
        Compiled = 8,
        Singleline = 16,
        IgnorePatternWhitespace = 32,
        RightToLeft = 64,
        ECMAScript = 256,
        CultureInvariant = 512,
    }

    public class Regex
    {
        private readonly string _pattern;
        private readonly RegexOptions _options;
        private readonly RegexNode _root;
        private readonly int _groupCount;              // including group 0
        private readonly string[] _groupNames;          // by number; numbers for unnamed groups

        public Regex(string pattern) : this(pattern, RegexOptions.None) { }

        public Regex(string pattern, RegexOptions options)
        {
            if (pattern == null) throw new ArgumentNullException("pattern");
            _pattern = pattern;
            _options = options;
            var parser = new RegexParser(pattern, options);
            _root = parser.Parse();
            _groupCount = parser.GroupCount;
            _groupNames = parser.GroupNames;
        }

        public RegexOptions Options { get { return _options; } }
        public override string ToString() { return _pattern; }

        public string[] GetGroupNames()
        {
            var copy = new string[_groupNames.Length];
            for (int i = 0; i < copy.Length; i++) copy[i] = _groupNames[i];
            return copy;
        }

        public int GroupNumberFromName(string name)
        {
            for (int i = 0; i < _groupNames.Length; i++)
                if (_groupNames[i] == name) return i;
            return -1;
        }

        // --- matching ------------------------------------------------------------------

        public bool IsMatch(string input) { return Match(input).Success; }

        public Match Match(string input) { return Match(input, 0); }

        public Match Match(string input, int startat)
        {
            if (input == null) throw new ArgumentNullException("input");
            if (startat < 0 || startat > input.Length) throw new ArgumentOutOfRangeException("startat");
            var state = new RegexState(input, _groupCount, _options);
            for (int start = startat; start <= input.Length; start++)
            {
                state.Reset();
                int end = -1;
                if (_root.Match(state, start, p => { end = p; return true; }))
                    return new System.Text.RegularExpressions.Match(this, input, start, end, state, _groupNames);
            }
            return System.Text.RegularExpressions.Match.Empty;
        }

        public MatchCollection Matches(string input) { return Matches(input, 0); }

        public MatchCollection Matches(string input, int startat)
        {
            if (input == null) throw new ArgumentNullException("input");
            var list = new List<Match>();
            var m = Match(input, startat);
            while (m.Success)
            {
                list.Add(m);
                m = m.NextMatch();
            }
            return new MatchCollection(list);
        }

        internal Match Next(Match previous)
        {
            int start = previous.Index + previous.Length;
            if (previous.Length == 0)
            {
                if (start >= previous.Input.Length) return System.Text.RegularExpressions.Match.Empty;
                start++;
            }
            return Match(previous.Input, start);
        }

        public string Replace(string input, string replacement)
        {
            if (input == null) throw new ArgumentNullException("input");
            if (replacement == null) throw new ArgumentNullException("replacement");
            var sb = new StringBuilder();
            int last = 0;
            for (var m = Match(input); m.Success; m = m.NextMatch())
            {
                sb.Append(input, last, m.Index - last);
                AppendReplacement(sb, m, replacement);
                last = m.Index + m.Length;
            }
            sb.Append(input, last, input.Length - last);
            return sb.ToString();
        }

        public string Replace(string input, MatchEvaluator evaluator)
        {
            if (input == null) throw new ArgumentNullException("input");
            if (evaluator == null) throw new ArgumentNullException("evaluator");
            var sb = new StringBuilder();
            int last = 0;
            for (var m = Match(input); m.Success; m = m.NextMatch())
            {
                sb.Append(input, last, m.Index - last);
                sb.Append(evaluator(m));
                last = m.Index + m.Length;
            }
            sb.Append(input, last, input.Length - last);
            return sb.ToString();
        }

        private void AppendReplacement(StringBuilder sb, Match m, string replacement)
        {
            for (int i = 0; i < replacement.Length; i++)
            {
                char c = replacement[i];
                if (c != '$' || i + 1 >= replacement.Length) { sb.Append(c); continue; }
                char n = replacement[i + 1];
                if (n == '$') { sb.Append('$'); i++; continue; }
                if (n == '&') { sb.Append(m.Value); i++; continue; }
                if (n >= '0' && n <= '9')
                {
                    int j = i + 1, number = 0;
                    while (j < replacement.Length && replacement[j] >= '0' && replacement[j] <= '9' && number * 10 + (replacement[j] - '0') < _groupCount)
                    {
                        number = number * 10 + (replacement[j] - '0');
                        j++;
                    }
                    if (j == i + 1) { sb.Append(c); continue; }
                    sb.Append(m.Groups[number].Value);
                    i = j - 1;
                    continue;
                }
                if (n == '{')
                {
                    int close = replacement.IndexOf('}', i + 2);
                    if (close > 0)
                    {
                        string name = replacement.Substring(i + 2, close - i - 2);
                        int number;
                        if (int.TryParse(name, out number) && number < _groupCount) { sb.Append(m.Groups[number].Value); i = close; continue; }
                        int byName = GroupNumberFromName(name);
                        if (byName >= 0) { sb.Append(m.Groups[byName].Value); i = close; continue; }
                    }
                }
                sb.Append(c);
            }
        }

        public string[] Split(string input)
        {
            if (input == null) throw new ArgumentNullException("input");
            var parts = new List<string>();
            int last = 0;
            for (var m = Match(input); m.Success; m = m.NextMatch())
            {
                parts.Add(input.Substring(last, m.Index - last));
                for (int g = 1; g < _groupCount; g++)
                    if (m.Groups[g].Success) parts.Add(m.Groups[g].Value);
                last = m.Index + m.Length;
            }
            parts.Add(input.Substring(last));
            return parts.ToArray();
        }

        // --- static helpers -------------------------------------------------------------

        public static bool IsMatch(string input, string pattern) { return new Regex(pattern).IsMatch(input); }
        public static bool IsMatch(string input, string pattern, RegexOptions options) { return new Regex(pattern, options).IsMatch(input); }
        public static Match Match(string input, string pattern) { return new Regex(pattern).Match(input); }
        public static Match Match(string input, string pattern, RegexOptions options) { return new Regex(pattern, options).Match(input); }
        public static MatchCollection Matches(string input, string pattern) { return new Regex(pattern).Matches(input); }
        public static MatchCollection Matches(string input, string pattern, RegexOptions options) { return new Regex(pattern, options).Matches(input); }
        public static string Replace(string input, string pattern, string replacement) { return new Regex(pattern).Replace(input, replacement); }
        public static string Replace(string input, string pattern, string replacement, RegexOptions options) { return new Regex(pattern, options).Replace(input, replacement); }
        public static string Replace(string input, string pattern, MatchEvaluator evaluator) { return new Regex(pattern).Replace(input, evaluator); }
        public static string[] Split(string input, string pattern) { return new Regex(pattern).Split(input); }
        public static string[] Split(string input, string pattern, RegexOptions options) { return new Regex(pattern, options).Split(input); }

        public static string Escape(string str)
        {
            if (str == null) throw new ArgumentNullException("str");
            var sb = new StringBuilder();
            foreach (char c in str)
            {
                switch (c)
                {
                    case '\\': case '*': case '+': case '?': case '|': case '{': case '[': case '(': case ')':
                    case '^': case '$': case '.': case '#': case ' ':
                        sb.Append('\\').Append(c); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\f': sb.Append("\\f"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
    }

    public delegate string MatchEvaluator(Match match);

    public class Capture
    {
        internal readonly string _text;
        internal readonly int _index, _length;

        internal Capture(string text, int index, int length)
        {
            _text = text;
            _index = index;
            _length = length;
        }

        public int Index { get { return _index; } }
        public int Length { get { return _length; } }
        public string Value { get { return _text == null ? "" : _text.Substring(_index, _length); } }
        public override string ToString() { return Value; }
    }

    public class Group : Capture
    {
        private readonly bool _success;
        private readonly string _name;

        internal Group(string text, int index, int length, bool success, string name) : base(text, index, length)
        {
            _success = success;
            _name = name;
        }

        public bool Success { get { return _success; } }
        public string Name { get { return _name; } }
    }

    public class Match : Group
    {
        private static readonly Match s_empty = new Match();
        private readonly Regex _regex;
        private readonly GroupCollection _groups;

        private Match() : base("", 0, 0, false, "0")
        {
            _groups = new GroupCollection(new Group[] { this });
        }

        internal Match(Regex regex, string input, int start, int end, RegexState state, string[] names)
            : base(input, start, end - start, true, "0")
        {
            _regex = regex;
            var groups = new Group[state.GroupCount];
            groups[0] = this;
            for (int g = 1; g < groups.Length; g++)
            {
                int s = state.Starts[g], e = state.Ends[g];
                groups[g] = s >= 0 ? new Group(input, s, e - s, true, names[g]) : new Group(input, 0, 0, false, names[g]);
            }
            _groups = new GroupCollection(groups);
        }

        public static Match Empty { get { return s_empty; } }
        internal string Input { get { return _text; } }
        public GroupCollection Groups { get { return _groups; } }

        public Match NextMatch()
        {
            if (_regex == null) return s_empty;
            return _regex.Next(this);
        }
    }

    public class GroupCollection : IEnumerable<Group>
    {
        private readonly Group[] _groups;

        internal GroupCollection(Group[] groups) { _groups = groups; }

        public int Count { get { return _groups.Length; } }

        public Group this[int groupnum]
        {
            get
            {
                if (groupnum < 0 || groupnum >= _groups.Length) return new Group("", 0, 0, false, "");
                return _groups[groupnum];
            }
        }

        public Group this[string groupname]
        {
            get
            {
                for (int i = 0; i < _groups.Length; i++)
                    if (_groups[i].Name == groupname) return _groups[i];
                return new Group("", 0, 0, false, groupname);
            }
        }

        public IEnumerator<Group> GetEnumerator()
        {
            var list = new List<Group>(_groups.Length);
            for (int i = 0; i < _groups.Length; i++) list.Add(_groups[i]);
            return list.GetEnumerator();
        }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
    }

    public class MatchCollection : IEnumerable<Match>
    {
        private readonly List<Match> _matches;

        internal MatchCollection(List<Match> matches) { _matches = matches; }

        public int Count { get { return _matches.Count; } }
        public Match this[int i] { get { return _matches[i]; } }

        public IEnumerator<Match> GetEnumerator() { return _matches.GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return _matches.GetEnumerator(); }
    }

    // --- the matcher -----------------------------------------------------------------------

    internal sealed class RegexState
    {
        public readonly string Input;
        public readonly int GroupCount;
        public readonly int[] Starts, Ends;
        public readonly RegexOptions Options;

        public RegexState(string input, int groupCount, RegexOptions options)
        {
            Input = input;
            GroupCount = groupCount;
            Starts = new int[groupCount];
            Ends = new int[groupCount];
            Options = options;
        }

        public void Reset()
        {
            for (int i = 0; i < GroupCount; i++) { Starts[i] = -1; Ends[i] = -1; }
        }

        public bool IgnoreCase { get { return (Options & RegexOptions.IgnoreCase) != 0; } }
    }

    // A node matches at `pos` and calls the continuation `next` with the end position; it
    // returns what the continuation returns (backtracking tries the alternatives).
    internal abstract class RegexNode
    {
        public abstract bool Match(RegexState s, int pos, Func<int, bool> next);

        internal static char Lower(char c)
        {
            if ((c >= 'A' && c <= 'Z') || (c >= 'À' && c <= 'Þ' && c != '×')) return (char)(c + 32);
            return c;
        }

        internal static bool IsWordChar(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' ||
                   (c >= 'À' && c <= 'ÿ' && c != '×' && c != '÷');
        }

        internal static bool IsSpace(char c)
        {
            return c == ' ' || (c >= '\t' && c <= '\r') || c == '\u0085' || c == ' ';
        }
    }

    internal sealed class CharNode : RegexNode
    {
        private readonly char _c;
        public CharNode(char c) { _c = c; }
        public override bool Match(RegexState s, int pos, Func<int, bool> next)
        {
            if (pos >= s.Input.Length) return false;
            char c = s.Input[pos];
            if (c == _c || (s.IgnoreCase && Lower(c) == Lower(_c))) return next(pos + 1);
            return false;
        }
    }

    internal sealed class AnyNode : RegexNode
    {
        public override bool Match(RegexState s, int pos, Func<int, bool> next)
        {
            if (pos >= s.Input.Length) return false;
            if (s.Input[pos] == '\n' && (s.Options & RegexOptions.Singleline) == 0) return false;
            return next(pos + 1);
        }
    }

    internal sealed class SetNode : RegexNode
    {
        private readonly List<char> _from = new List<char>();
        private readonly List<char> _to = new List<char>();
        private readonly List<char> _classes = new List<char>();   // d D w W s S
        public bool Negated;

        public void AddRange(char from, char to) { _from.Add(from); _to.Add(to); }
        public void AddClass(char c) { _classes.Add(c); }

        public bool Contains(char c, bool ignoreCase)
        {
            bool found = Test(c) || (ignoreCase && (Test(Lower(c)) || Test(Upper(c))));
            return found != Negated;
        }

        private static char Upper(char c)
        {
            if ((c >= 'a' && c <= 'z') || (c >= 'à' && c <= 'þ' && c != '÷')) return (char)(c - 32);
            return c;
        }

        private bool Test(char c)
        {
            for (int i = 0; i < _from.Count; i++)
                if (c >= _from[i] && c <= _to[i]) return true;
            for (int i = 0; i < _classes.Count; i++)
            {
                switch (_classes[i])
                {
                    case 'd': if (c >= '0' && c <= '9') return true; break;
                    case 'D': if (!(c >= '0' && c <= '9')) return true; break;
                    case 'w': if (IsWordChar(c)) return true; break;
                    case 'W': if (!IsWordChar(c)) return true; break;
                    case 's': if (IsSpace(c)) return true; break;
                    case 'S': if (!IsSpace(c)) return true; break;
                }
            }
            return false;
        }

        public override bool Match(RegexState s, int pos, Func<int, bool> next)
        {
            if (pos >= s.Input.Length) return false;
            return Contains(s.Input[pos], s.IgnoreCase) && next(pos + 1);
        }
    }

    internal sealed class AnchorNode : RegexNode
    {
        private readonly char _kind;   // ^ $ A z Z b B G
        public AnchorNode(char kind) { _kind = kind; }

        public override bool Match(RegexState s, int pos, Func<int, bool> next)
        {
            string t = s.Input;
            bool multiline = (s.Options & RegexOptions.Multiline) != 0;
            bool ok;
            switch (_kind)
            {
                case '^': ok = pos == 0 || (multiline && t[pos - 1] == '\n'); break;
                case '$': ok = pos == t.Length || (pos == t.Length - 1 && t[pos] == '\n') || (multiline && t[pos] == '\n'); break;
                case 'A': ok = pos == 0; break;
                case 'z': ok = pos == t.Length; break;
                case 'Z': ok = pos == t.Length || (pos == t.Length - 1 && t[pos] == '\n'); break;
                default:
                {
                    bool before = pos > 0 && IsWordChar(t[pos - 1]);
                    bool after = pos < t.Length && IsWordChar(t[pos]);
                    ok = (before != after) == (_kind == 'b');
                    break;
                }
            }
            return ok && next(pos);
        }
    }

    internal sealed class ConcatNode : RegexNode
    {
        public readonly List<RegexNode> Items = new List<RegexNode>();

        public override bool Match(RegexState s, int pos, Func<int, bool> next) { return MatchFrom(0, s, pos, next); }

        private bool MatchFrom(int i, RegexState s, int pos, Func<int, bool> next)
        {
            if (i == Items.Count) return next(pos);
            return Items[i].Match(s, pos, p => MatchFrom(i + 1, s, p, next));
        }
    }

    internal sealed class AltNode : RegexNode
    {
        public readonly List<RegexNode> Options = new List<RegexNode>();

        public override bool Match(RegexState s, int pos, Func<int, bool> next)
        {
            for (int i = 0; i < Options.Count; i++)
                if (Options[i].Match(s, pos, next)) return true;
            return false;
        }
    }

    internal sealed class GroupNode : RegexNode
    {
        private readonly RegexNode _inner;
        public int Number;   // -1: not capturing

        public GroupNode(RegexNode inner, int number) { _inner = inner; Number = number; }

        public override bool Match(RegexState s, int pos, Func<int, bool> next)
        {
            if (Number < 0) return _inner.Match(s, pos, next);
            int oldStart = s.Starts[Number], oldEnd = s.Ends[Number];
            if (_inner.Match(s, pos, end =>
            {
                int keepStart = s.Starts[Number], keepEnd = s.Ends[Number];
                s.Starts[Number] = pos;
                s.Ends[Number] = end;
                if (next(end)) return true;
                s.Starts[Number] = keepStart;
                s.Ends[Number] = keepEnd;
                return false;
            }))
                return true;
            s.Starts[Number] = oldStart;
            s.Ends[Number] = oldEnd;
            return false;
        }
    }

    internal sealed class LookaheadNode : RegexNode
    {
        private readonly RegexNode _inner;
        private readonly bool _negative;

        public LookaheadNode(RegexNode inner, bool negative) { _inner = inner; _negative = negative; }

        public override bool Match(RegexState s, int pos, Func<int, bool> next)
        {
            bool found = _inner.Match(s, pos, p => true);
            return found != _negative && next(pos);
        }
    }

    internal sealed class BackrefNode : RegexNode
    {
        public int Number;
        public string Name;

        public override bool Match(RegexState s, int pos, Func<int, bool> next)
        {
            int start = s.Starts[Number], end = s.Ends[Number];
            if (start < 0) return false;   // .NET: a backreference to an unmatched group fails
            int length = end - start;
            if (pos + length > s.Input.Length) return false;
            for (int i = 0; i < length; i++)
            {
                char a = s.Input[start + i], b = s.Input[pos + i];
                if (a != b && !(s.IgnoreCase && Lower(a) == Lower(b))) return false;
            }
            return next(pos + length);
        }
    }

    internal sealed class RepeatNode : RegexNode
    {
        private readonly RegexNode _inner;
        private readonly int _min, _max;   // _max -1: unbounded
        private readonly bool _lazy;

        public RepeatNode(RegexNode inner, int min, int max, bool lazy) { _inner = inner; _min = min; _max = max; _lazy = lazy; }

        public override bool Match(RegexState s, int pos, Func<int, bool> next) { return Step(s, pos, 0, next); }

        private bool Step(RegexState s, int pos, int count, Func<int, bool> next)
        {
            bool more = _max < 0 || count < _max;
            if (_lazy)
            {
                if (count >= _min && next(pos)) return true;
                return more && _inner.Match(s, pos, p => (p != pos || count < _min) && Step(s, p, count + 1, next));
            }
            // a zero-length iteration after the minimum ends the loop (no infinite repeat)
            if (more && _inner.Match(s, pos, p => (p != pos || count < _min) && Step(s, p, count + 1, next))) return true;
            return count >= _min && next(pos);
        }
    }

    // --- the parser --------------------------------------------------------------------------

    internal sealed class RegexParser
    {
        private readonly string _p;
        private readonly RegexOptions _options;
        private int _i;
        private int _unnamed;
        private readonly List<GroupNode> _unnamedGroups = new List<GroupNode>();
        private readonly List<KeyValuePair<string, GroupNode>> _namedGroups = new List<KeyValuePair<string, GroupNode>>();
        private readonly List<BackrefNode> _namedRefs = new List<BackrefNode>();

        public int GroupCount;
        public string[] GroupNames;

        public RegexParser(string pattern, RegexOptions options)
        {
            _p = pattern;
            _options = options;
            if ((options & (RegexOptions.RightToLeft | RegexOptions.ECMAScript | RegexOptions.IgnorePatternWhitespace)) != 0)
                throw new NotSupportedException("Regex options RightToLeft, ECMAScript and IgnorePatternWhitespace are not supported");
        }

        private ArgumentException Error(string what)
        {
            return new ArgumentException("Invalid pattern '" + _p + "' at offset " + _i + ". " + what);
        }

        public RegexNode Parse()
        {
            var root = ParseAlternation();
            if (_i < _p.Length) throw Error("Too many )'s.");
            // .NET numbering: unnamed groups 1..n by position, then named groups.
            int number = 1;
            var names = new List<string>();
            names.Add("0");
            foreach (var g in _unnamedGroups) { g.Number = number++; names.Add(g.Number.ToString()); }
            foreach (var kv in _namedGroups)
            {
                int existing = names.IndexOf(kv.Key);
                if (existing >= 0) kv.Value.Number = existing;
                else { kv.Value.Number = number++; names.Add(kv.Key); }
            }
            foreach (var r in _namedRefs)
            {
                r.Number = names.IndexOf(r.Name);
                if (r.Number < 0) throw Error("Reference to undefined group name '" + r.Name + "'.");
            }
            GroupCount = number;
            GroupNames = names.ToArray();
            return root;
        }

        private RegexNode ParseAlternation()
        {
            var first = ParseConcat();
            if (_i >= _p.Length || _p[_i] != '|') return first;
            var alt = new AltNode();
            alt.Options.Add(first);
            while (_i < _p.Length && _p[_i] == '|')
            {
                _i++;
                alt.Options.Add(ParseConcat());
            }
            return alt;
        }

        private RegexNode ParseConcat()
        {
            var concat = new ConcatNode();
            while (_i < _p.Length && _p[_i] != '|' && _p[_i] != ')')
            {
                var atom = ParseAtom();
                concat.Items.Add(ParseQuantifier(atom));
            }
            return concat.Items.Count == 1 ? concat.Items[0] : concat;
        }

        private RegexNode ParseQuantifier(RegexNode atom)
        {
            if (_i >= _p.Length) return atom;
            int min, max;
            char c = _p[_i];
            if (c == '*') { min = 0; max = -1; _i++; }
            else if (c == '+') { min = 1; max = -1; _i++; }
            else if (c == '?') { min = 0; max = 1; _i++; }
            else if (c == '{' && TryBraces(out min, out max)) { }
            else return atom;
            bool lazy = false;
            if (_i < _p.Length && _p[_i] == '?') { lazy = true; _i++; }
            else if (_i < _p.Length && _p[_i] == '+') throw new NotSupportedException("Possessive quantifiers are not supported");
            if (_i < _p.Length && (_p[_i] == '*' || _p[_i] == '+' || _p[_i] == '?' || (_p[_i] == '{' && IsBraces())))
                throw Error("Nested quantifier.");
            return new RepeatNode(atom, min, max, lazy);
        }

        private bool IsBraces()
        {
            int save = _i, min, max;
            bool ok = TryBraces(out min, out max);
            _i = save;
            return ok;
        }

        // {n} {n,} {n,m}; anything else is a literal '{'
        private bool TryBraces(out int min, out int max)
        {
            min = max = 0;
            int j = _i + 1, n = 0, digits = 0;
            while (j < _p.Length && _p[j] >= '0' && _p[j] <= '9') { n = n * 10 + (_p[j] - '0'); j++; digits++; }
            if (digits == 0 || j >= _p.Length) return false;
            if (_p[j] == '}') { min = max = n; _i = j + 1; return true; }
            if (_p[j] != ',') return false;
            j++;
            int m = 0, mdigits = 0;
            while (j < _p.Length && _p[j] >= '0' && _p[j] <= '9') { m = m * 10 + (_p[j] - '0'); j++; mdigits++; }
            if (j >= _p.Length || _p[j] != '}') return false;
            min = n;
            max = mdigits == 0 ? -1 : m;
            if (max >= 0 && max < min) throw Error("Illegal {x,y} with x > y.");
            _i = j + 1;
            return true;
        }

        private RegexNode ParseAtom()
        {
            char c = _p[_i++];
            switch (c)
            {
                case '.': return new AnyNode();
                case '^': return new AnchorNode('^');
                case '$': return new AnchorNode('$');
                case '(': return ParseGroup();
                case '[': return ParseClass();
                case '\\': return ParseEscape();
                case '*': case '+': case '?': throw Error("Quantifier following nothing.");
                default: return new CharNode(c);
            }
        }

        private RegexNode ParseGroup()
        {
            bool explicitCapture = (_options & RegexOptions.ExplicitCapture) != 0;
            if (_i < _p.Length && _p[_i] == '?')
            {
                _i++;
                if (_i >= _p.Length) throw Error("Unrecognized grouping construct.");
                char k = _p[_i];
                if (k == ':') { _i++; return CloseGroup(new GroupNode(ParseAlternation(), -1)); }
                if (k == '=' || k == '!') { _i++; var inner = ParseAlternation(); Expect(')'); return new LookaheadNode(inner, k == '!'); }
                if (k == '<' && _i + 1 < _p.Length && (_p[_i + 1] == '=' || _p[_i + 1] == '!'))
                    throw new NotSupportedException("Lookbehind is not supported");
                if (k == '<' || k == '\'')
                {
                    char end = k == '<' ? '>' : '\'';
                    int close = _p.IndexOf(end, _i + 1);
                    if (close < 0) throw Error("Invalid group name.");
                    string name = _p.Substring(_i + 1, close - _i - 1);
                    _i = close + 1;
                    var named = new GroupNode(ParseAlternation(), 0);
                    _namedGroups.Add(new KeyValuePair<string, GroupNode>(name, named));
                    return CloseGroup(named);
                }
                throw new NotSupportedException("Regex construct (?" + k + " is not supported");
            }
            var group = new GroupNode(null, -1);
            if (!explicitCapture) _unnamedGroups.Add(group);
            var body = ParseAlternation();
            var result = new GroupNode(body, -1);
            if (!explicitCapture)
            {
                _unnamedGroups[_unnamedGroups.IndexOf(group)] = result;
            }
            return CloseGroup(result);
        }

        private RegexNode CloseGroup(RegexNode node)
        {
            Expect(')');
            return node;
        }

        private void Expect(char c)
        {
            if (_i >= _p.Length || _p[_i] != c) throw Error("Not enough )'s.");
            _i++;
        }

        private RegexNode ParseClass()
        {
            var set = new SetNode();
            if (_i < _p.Length && _p[_i] == '^') { set.Negated = true; _i++; }
            bool first = true;
            while (_i < _p.Length && (_p[_i] != ']' || first))
            {
                first = false;
                char c = _p[_i++];
                char lo;
                if (c == '\\')
                {
                    if (_i >= _p.Length) throw Error("Illegal \\ at end of pattern.");
                    char e = _p[_i++];
                    if ("dDwWsS".IndexOf(e) >= 0) { set.AddClass(e); continue; }
                    lo = EscapeChar(e);
                }
                else lo = c;
                if (_i + 1 < _p.Length && _p[_i] == '-' && _p[_i + 1] != ']')
                {
                    _i++;
                    char hc = _p[_i++];
                    char hi = hc == '\\' ? EscapeChar(_p[_i++]) : hc;
                    if (hi < lo) throw Error("[x-y] range in reverse order.");
                    set.AddRange(lo, hi);
                }
                else set.AddRange(lo, lo);
            }
            if (_i >= _p.Length) throw Error("Unterminated [] set.");
            _i++;
            return set;
        }

        private RegexNode ParseEscape()
        {
            if (_i >= _p.Length) throw Error("Illegal \\ at end of pattern.");
            char e = _p[_i++];
            switch (e)
            {
                case 'd': case 'D': case 'w': case 'W': case 's': case 'S':
                {
                    var set = new SetNode();
                    set.AddClass(e);
                    return set;
                }
                case 'b': return new AnchorNode('b');
                case 'B': return new AnchorNode('B');
                case 'A': return new AnchorNode('A');
                case 'z': return new AnchorNode('z');
                case 'Z': return new AnchorNode('Z');
                case 'k':
                {
                    if (_i < _p.Length && (_p[_i] == '<' || _p[_i] == '\''))
                    {
                        char end = _p[_i] == '<' ? '>' : '\'';
                        int close = _p.IndexOf(end, _i + 1);
                        if (close < 0) throw Error("Malformed \\k<...> named back reference.");
                        var r = new BackrefNode { Name = _p.Substring(_i + 1, close - _i - 1) };
                        _i = close + 1;
                        int number;
                        if (int.TryParse(r.Name, out number)) { r.Number = number; return r; }
                        _namedRefs.Add(r);
                        return r;
                    }
                    throw Error("Malformed \\k<...> named back reference.");
                }
            }
            if (e >= '1' && e <= '9')
            {
                int number = e - '0';
                while (_i < _p.Length && _p[_i] >= '0' && _p[_i] <= '9') number = number * 10 + (_p[_i++] - '0');
                return new BackrefNode { Number = number };
            }
            return new CharNode(EscapeChar(e));
        }

        private char EscapeChar(char e)
        {
            switch (e)
            {
                case 't': return '\t';
                case 'n': return '\n';
                case 'r': return '\r';
                case 'f': return '\f';
                case 'v': return '\v';
                case 'a': return '\a';
                case 'e': return '\u001B';
                case '0': return '\0';
                case 'x': return (char)Hex(2);
                case 'u': return (char)Hex(4);
                default:
                    if ((e >= 'a' && e <= 'z') || (e >= 'A' && e <= 'Z'))
                        throw Error("Unrecognized escape sequence \\" + e + ".");
                    return e;
            }
        }

        private int Hex(int digits)
        {
            int v = 0;
            for (int k = 0; k < digits; k++)
            {
                if (_i >= _p.Length) throw Error("Insufficient hexadecimal digits.");
                char h = _p[_i++];
                int d = h >= '0' && h <= '9' ? h - '0' : h >= 'a' && h <= 'f' ? h - 'a' + 10 : h >= 'A' && h <= 'F' ? h - 'A' + 10 : -1;
                if (d < 0) throw Error("Insufficient hexadecimal digits.");
                v = v * 16 + d;
            }
            return v;
        }
    }
}
