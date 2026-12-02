// MonoGame Homebrew Toolkit addition: System.Math natives (not in upstream IL2C).
// Only static methods; System.Math has no instances.

#ifndef System_Math_H__
#define System_Math_H__

#pragma once

#include <il2c.h>

#ifdef __cplusplus
extern "C" {
#endif

extern double System_Math_Sqrt__System_Double(double d);
extern double System_Math_Sin__System_Double(double a);
extern double System_Math_Cos__System_Double(double d);
extern double System_Math_Tan__System_Double(double a);
extern double System_Math_Asin__System_Double(double d);
extern double System_Math_Acos__System_Double(double d);
extern double System_Math_Atan__System_Double(double d);
extern double System_Math_Atan2__System_Double_System_Double(double y, double x);
extern double System_Math_Pow__System_Double_System_Double(double x, double y);
extern double System_Math_Exp__System_Double(double d);
extern double System_Math_Log__System_Double(double d);
extern double System_Math_Floor__System_Double(double d);
extern double System_Math_Ceiling__System_Double(double a);
extern double System_Math_Round__System_Double(double a);
extern double System_Math_IEEERemainder__System_Double_System_Double(double x, double y);

extern int32_t System_Math_Abs__System_Int32(int32_t value);
extern float System_Math_Abs__System_Single(float value);
extern double System_Math_Abs__System_Double(double value);

extern int32_t System_Math_Min__System_Int32_System_Int32(int32_t a, int32_t b);
extern int32_t System_Math_Clamp__System_Int32_System_Int32_System_Int32(int32_t value, int32_t min, int32_t max);
extern float System_Math_Clamp__System_Single_System_Single_System_Single(float value, float min, float max);
extern double System_Math_Clamp__System_Double_System_Double_System_Double(double value, double min, double max);
extern float System_Math_Min__System_Single_System_Single(float a, float b);
extern double System_Math_Min__System_Double_System_Double(double a, double b);
extern int32_t System_Math_Max__System_Int32_System_Int32(int32_t a, int32_t b);
extern float System_Math_Max__System_Single_System_Single(float a, float b);
extern double System_Math_Max__System_Double_System_Double(double a, double b);

extern int32_t System_Math_Sign__System_Int32(int32_t value);
extern int32_t System_Math_Sign__System_Single(float value);
extern int32_t System_Math_Sign__System_Double(double value);

#ifdef __cplusplus
}
#endif

#endif
