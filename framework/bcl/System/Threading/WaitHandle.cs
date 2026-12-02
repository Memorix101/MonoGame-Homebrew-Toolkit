// IAsyncResult, AsyncCallback, WaitHandle and ManualResetEvent: enough for XNA's
// StorageDevice.BeginShowSelector/BeginOpenContainer pattern, whose operations complete at
// once here (no threads). WaitOne returns at once when the handle is set.

using System.Threading;

namespace System
{
    public interface IAsyncResult
    {
        object AsyncState { get; }
        WaitHandle AsyncWaitHandle { get; }
        bool CompletedSynchronously { get; }
        bool IsCompleted { get; }
    }

    public delegate void AsyncCallback(IAsyncResult ar);
}

namespace System.Threading
{
    public abstract class WaitHandle : IDisposable
    {
        public const int WaitTimeout = 258;
        internal bool Signaled;

        public virtual bool WaitOne() { return Signaled; }
        public virtual bool WaitOne(int millisecondsTimeout) { return Signaled; }
        public virtual bool WaitOne(TimeSpan timeout) { return Signaled; }
        public virtual bool WaitOne(int millisecondsTimeout, bool exitContext) { return Signaled; }
        public virtual void Close() { }
        public void Dispose() { Close(); }
    }

    public class EventWaitHandle : WaitHandle
    {
        public EventWaitHandle(bool initialState) { Signaled = initialState; }
        public bool Set() { Signaled = true; return true; }
        public bool Reset() { Signaled = false; return true; }
    }

    public sealed class ManualResetEvent : EventWaitHandle
    {
        public ManualResetEvent(bool initialState) : base(initialState) { }
    }

    public sealed class AutoResetEvent : EventWaitHandle
    {
        public AutoResetEvent(bool initialState) : base(initialState) { }

        public override bool WaitOne()
        {
            bool was = Signaled;
            Signaled = false;
            return was;
        }
    }
}
