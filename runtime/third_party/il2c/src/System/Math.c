// MonoGame Homebrew Toolkit addition: System.Math natives (not in upstream IL2C).
// Behavior follows .NET: Round is banker's rounding (MidpointRounding.ToEven),
// Min/Max propagate NaN, Abs(int.MinValue) would throw OverflowException in .NET (not checked here).

#include "il2c_private.h"
#include <math.h>

double System_Math_Sqrt__System_Double(double d) { return sqrt(d); }
double System_Math_Sin__System_Double(double a) { return sin(a); }
double System_Math_Cos__System_Double(double d) { return cos(d); }
double System_Math_Tan__System_Double(double a) { return tan(a); }
double System_Math_Asin__System_Double(double d) { return asin(d); }
double System_Math_Acos__System_Double(double d) { return acos(d); }
double System_Math_Atan__System_Double(double d) { return atan(d); }
double System_Math_Atan2__System_Double_System_Double(double y, double x) { return atan2(y, x); }
double System_Math_Pow__System_Double_System_Double(double x, double y) { return pow(x, y); }
double System_Math_Exp__System_Double(double d) { return exp(d); }
double System_Math_Log__System_Double(double d) { return log(d); }
double System_Math_Floor__System_Double(double d) { return floor(d); }
double System_Math_Ceiling__System_Double(double a) { return ceil(a); }

double System_Math_Round__System_Double(double a)
{
    // Banker's rounding, like .NET Math.Round(double).
    double r = floor(a + 0.5);
    if ((r - a) == 0.5 && fmod(r, 2.0) != 0.0) r -= 1.0;
    return r;
}

// x - y * n, n = x / y rounded to the nearest integer, ties to even (IEEE 754 remainder).
double System_Math_IEEERemainder__System_Double_System_Double(double x, double y) { return remainder(x, y); }

int32_t System_Math_Abs__System_Int32(int32_t value) { return value < 0 ? -value : value; }
float System_Math_Abs__System_Single(float value) { return fabsf(value); }
double System_Math_Abs__System_Double(double value) { return fabs(value); }

int32_t System_Math_Min__System_Int32_System_Int32(int32_t a, int32_t b) { return a < b ? a : b; }
float System_Math_Min__System_Single_System_Single(float a, float b) { return (a < b || isnan(a)) ? a : b; }
double System_Math_Min__System_Double_System_Double(double a, double b) { return (a < b || isnan(a)) ? a : b; }
int32_t System_Math_Max__System_Int32_System_Int32(int32_t a, int32_t b) { return a > b ? a : b; }
float System_Math_Max__System_Single_System_Single(float a, float b) { return (a > b || isnan(a)) ? a : b; }
double System_Math_Max__System_Double_System_Double(double a, double b) { return (a > b || isnan(a)) ? a : b; }

int32_t System_Math_Sign__System_Int32(int32_t value) { return (value > 0) - (value < 0); }
int32_t System_Math_Sign__System_Single(float value) { return (value > 0.0f) - (value < 0.0f); }
int32_t System_Math_Sign__System_Double(double value) { return (value > 0.0) - (value < 0.0); }

// MonoGame Homebrew Toolkit addition (fix 57): Math.Clamp as .NET (NaN stays NaN; min > max is
// an ArgumentException in .NET, here the bounds are used as given).
int32_t System_Math_Clamp__System_Int32_System_Int32_System_Int32(int32_t value, int32_t min, int32_t max)
{
    return value < min ? min : value > max ? max : value;
}
float System_Math_Clamp__System_Single_System_Single_System_Single(float value, float min, float max)
{
    return value < min ? min : value > max ? max : value;
}
double System_Math_Clamp__System_Double_System_Double_System_Double(double value, double min, double max)
{
    return value < min ? min : value > max ? max : value;
}
