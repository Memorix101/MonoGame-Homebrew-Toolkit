// System.Diagnostics.Debug for the MonoGame Homebrew Toolkit.
//
// As in .NET the methods are [Conditional("DEBUG")]: the C# compiler drops the calls of a
// game built without DEBUG (the runtime builds games in Release). In a DEBUG build they write
// to the runtime's debug output (stdout on the PC, the serial port on the consoles).

using System.Diagnostics.CodeAnalysis;

namespace System.Diagnostics
{
    public static class Debug
    {
        [Conditional("DEBUG")]
        public static void WriteLine(string message) { Console.WriteLine(message); }

        [Conditional("DEBUG")]
        public static void WriteLine(object value) { Console.WriteLine(value == null ? "" : value.ToString()); }

        [Conditional("DEBUG")]
        public static void WriteLine(string message, string category)
        {
            Console.WriteLine(category == null ? message : category + ": " + message);
        }

        [Conditional("DEBUG")]
        public static void Write(string message) { Console.Write(message); }

        [Conditional("DEBUG")]
        public static void Print(string message) { Console.WriteLine(message); }

        [Conditional("DEBUG")]
        public static void Assert([DoesNotReturnIf(false)] bool condition)
        {
            if (!condition) Fail("Assertion failed.");
        }

        [Conditional("DEBUG")]
        public static void Assert([DoesNotReturnIf(false)] bool condition, string message)
        {
            if (!condition) Fail(message);
        }

        [Conditional("DEBUG")]
        public static void Fail(string message)
        {
            Console.WriteLine("Debug.Fail: " + message);
            throw new InvalidOperationException(message);
        }
    }
}
