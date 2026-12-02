// .NET exception types that the IL2C runtime does not have (it has Exception, SystemException,
// NullReferenceException, IndexOutOfRangeException, InvalidCastException, FormatException,
// NotImplementedException, IOException, FileNotFoundException).
//
// Simplified against .NET: Message is the message passed in (.NET appends the parameter name
// for argument exceptions), inner exceptions are not kept (the runtime's Exception has no
// field for them), default messages are shorter.

namespace System
{
    public class ArgumentException : SystemException
    {
        private readonly string _paramName;

        public ArgumentException() : base("Value does not fall within the expected range.") { }
        public ArgumentException(string message) : base(message) { }
        public ArgumentException(string message, Exception innerException) : base(message) { }
        public ArgumentException(string message, string paramName) : base(message) { _paramName = paramName; }

        public virtual string ParamName { get { return _paramName; } }
    }

    public class ArgumentNullException : ArgumentException
    {
        public ArgumentNullException() : base("Value cannot be null.") { }
        public ArgumentNullException(string paramName) : base("Value cannot be null.", paramName) { }
        public ArgumentNullException(string paramName, string message) : base(message, paramName) { }
    }

    public class ArgumentOutOfRangeException : ArgumentException
    {
        public ArgumentOutOfRangeException() : base("Specified argument was out of the range of valid values.") { }
        public ArgumentOutOfRangeException(string paramName) : base("Specified argument was out of the range of valid values.", paramName) { }
        public ArgumentOutOfRangeException(string paramName, string message) : base(message, paramName) { }
    }

    public class InvalidOperationException : SystemException
    {
        public InvalidOperationException() : base("Operation is not valid due to the current state of the object.") { }
        public InvalidOperationException(string message) : base(message) { }
        public InvalidOperationException(string message, Exception innerException) : base(message) { }
    }

    public class NotSupportedException : SystemException
    {
        public NotSupportedException() : base("Specified method is not supported.") { }
        public NotSupportedException(string message) : base(message) { }
    }

    public class ObjectDisposedException : InvalidOperationException
    {
        public ObjectDisposedException(string objectName) : base("Cannot access a disposed object.") { }
        public ObjectDisposedException(string objectName, string message) : base(message) { }
    }

    public class DivideByZeroException : SystemException
    {
        public DivideByZeroException() : base("Attempted to divide by zero.") { }
        public DivideByZeroException(string message) : base(message) { }
    }

    // OverflowException is a runtime type (runtime/third_party/il2c, fix 50): checked arithmetic
    // in C throws it.
}

namespace System.Collections.Generic
{
    public class KeyNotFoundException : SystemException
    {
        public KeyNotFoundException() : base("The given key was not present in the dictionary.") { }
        public KeyNotFoundException(string message) : base(message) { }
    }
}
