// System.Globalization.CultureInfo, NumberFormatInfo and NumberStyles: the invariant culture
// only. Games pass CultureInfo.InvariantCulture to Parse/ToString so that "1.5" reads the same
// everywhere; the runtime's number formatting and parsing is the invariant culture's, so the
// provider is accepted and ignored (MgrtNumbers.c, IL2C fix 57). CurrentCulture is the
// invariant culture too (the consoles have no locale).

namespace System.Globalization
{
    [Flags]
    public enum NumberStyles
    {
        None = 0, AllowLeadingWhite = 1, AllowTrailingWhite = 2, AllowLeadingSign = 4, AllowTrailingSign = 8,
        AllowParentheses = 16, AllowDecimalPoint = 32, AllowThousands = 64, AllowExponent = 128,
        AllowCurrencySymbol = 256, AllowHexSpecifier = 512,
        Integer = AllowLeadingWhite | AllowTrailingWhite | AllowLeadingSign,
        HexNumber = AllowLeadingWhite | AllowTrailingWhite | AllowHexSpecifier,
        Number = Integer | AllowTrailingSign | AllowDecimalPoint | AllowThousands,
        Float = Integer | AllowDecimalPoint | AllowExponent,
        Currency = Number | AllowParentheses | AllowCurrencySymbol,
        Any = Currency | AllowExponent,
    }

    public sealed class NumberFormatInfo : IFormatProvider
    {
        private static readonly NumberFormatInfo invariant = new NumberFormatInfo();

        public static NumberFormatInfo InvariantInfo { get { return invariant; } }
        public static NumberFormatInfo CurrentInfo { get { return invariant; } }

        public string NumberDecimalSeparator { get { return "."; } }
        public string NumberGroupSeparator { get { return ","; } }
        public string NegativeSign { get { return "-"; } }
        public string PositiveSign { get { return "+"; } }
        public string PercentSymbol { get { return "%"; } }
        public string NaNSymbol { get { return "NaN"; } }
        public string PositiveInfinitySymbol { get { return "Infinity"; } }
        public string NegativeInfinitySymbol { get { return "-Infinity"; } }

        public object GetFormat(Type formatType) { return this; }
    }

    public class CultureInfo : IFormatProvider
    {
        private static readonly CultureInfo invariant = new CultureInfo("");

        public CultureInfo(string name) { Name = name ?? ""; }

        public static CultureInfo InvariantCulture { get { return invariant; } }
        public static CultureInfo CurrentCulture { get { return invariant; } set { } }
        public static CultureInfo CurrentUICulture { get { return invariant; } set { } }

        public string Name { get; private set; }
        public NumberFormatInfo NumberFormat { get { return NumberFormatInfo.InvariantInfo; } }

        public virtual object GetFormat(Type formatType) { return NumberFormatInfo.InvariantInfo; }

        public override string ToString() { return Name; }
    }
}
