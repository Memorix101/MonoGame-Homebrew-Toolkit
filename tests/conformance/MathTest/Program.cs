using System;
using Microsoft.Xna.Framework;

namespace MathTest
{
    // Prints results of the XNA math types in a fixed format. Floats are printed by F()
    // with integer arithmetic (5 decimals), so the output does not depend on how the runtime
    // formats floats.
    public static class Program
    {
        static string F(float v)
        {
            if (v != v) return "nan";
            if (v > 1e12f) return "+inf";
            if (v < -1e12f) return "-inf";
            long q = (long)Math.Round((double)v * 100000.0);
            bool neg = q < 0;
            if (neg) q = -q;
            long ip = q / 100000, fp = q % 100000;
            string frac = fp.ToString();
            while (frac.Length < 5) frac = "0" + frac;
            return (neg ? "-" : "") + ip.ToString() + "." + frac;
        }

        static string V(Vector2 v) { return "(" + F(v.X) + " " + F(v.Y) + ")"; }
        static string V(Vector3 v) { return "(" + F(v.X) + " " + F(v.Y) + " " + F(v.Z) + ")"; }
        static string V(Vector4 v) { return "(" + F(v.X) + " " + F(v.Y) + " " + F(v.Z) + " " + F(v.W) + ")"; }
        static string Q(Quaternion q) { return "(" + F(q.X) + " " + F(q.Y) + " " + F(q.Z) + " " + F(q.W) + ")"; }
        static string M(Matrix m)
        {
            return "[" + F(m.M11) + " " + F(m.M12) + " " + F(m.M13) + " " + F(m.M14) + " | " +
                   F(m.M21) + " " + F(m.M22) + " " + F(m.M23) + " " + F(m.M24) + " | " +
                   F(m.M31) + " " + F(m.M32) + " " + F(m.M33) + " " + F(m.M34) + " | " +
                   F(m.M41) + " " + F(m.M42) + " " + F(m.M43) + " " + F(m.M44) + "]";
        }
        static string R(Rectangle r) { return "{" + r.X.ToString() + " " + r.Y.ToString() + " " + r.Width.ToString() + " " + r.Height.ToString() + "}"; }
        static string C(Color c) { return "#" + c.R.ToString() + "," + c.G.ToString() + "," + c.B.ToString() + "," + c.A.ToString(); }
        static string B(bool b) { return b ? "true" : "false"; }

        static void P(string name, string value) { Console.WriteLine(name + " = " + value); }

        static T Unbox<T>(object o) { return (T)o; }

        public class Nested { }

        public static int Main()
        {
            // --- MathHelper
            P("ToRadians(90)", F(MathHelper.ToRadians(90f)));
            P("ToDegrees(1)", F(MathHelper.ToDegrees(1f)));
            P("Clamp(5,0,3)", F(MathHelper.Clamp(5f, 0f, 3f)));
            P("ClampInt(-2,0,3)", MathHelper.Clamp(-2, 0, 3).ToString());
            P("Lerp", F(MathHelper.Lerp(2f, 10f, 0.25f)));
            P("SmoothStep", F(MathHelper.SmoothStep(0f, 1f, 0.3f)));
            P("WrapAngle(4)", F(MathHelper.WrapAngle(4f)));
            P("WrapAngle(-7)", F(MathHelper.WrapAngle(-7f)));
            P("Hermite", F(MathHelper.Hermite(1f, 2f, 3f, 4f, 0.5f)));
            P("CatmullRom", F(MathHelper.CatmullRom(1f, 2f, 3f, 4f, 0.3f)));
            P("Barycentric", F(MathHelper.Barycentric(1f, 2f, 3f, 0.2f, 0.3f)));
            P("Distance", F(MathHelper.Distance(-3f, 4f)));

            // --- Vector2
            var a = new Vector2(3f, -4f);
            var b = new Vector2(1.5f, 2f);
            P("v2 a+b", V(a + b));
            P("v2 a-b", V(a - b));
            P("v2 a*2", V(a * 2f));
            P("v2 a/3", V(a / 3f));
            P("v2 a*b", V(a * b));
            P("v2 -a", V(-a));
            P("v2 Length", F(a.Length()));
            P("v2 LengthSquared", F(a.LengthSquared()));
            P("v2 Normalize", V(Vector2.Normalize(a)));
            var n = a; n.Normalize();
            P("v2 a.Normalize()", V(n));
            P("v2 Distance", F(Vector2.Distance(a, b)));
            P("v2 Dot", F(Vector2.Dot(a, b)));
            P("v2 Lerp", V(Vector2.Lerp(a, b, 0.3f)));
            P("v2 Min", V(Vector2.Min(a, b)));
            P("v2 Max", V(Vector2.Max(a, b)));
            P("v2 Clamp", V(Vector2.Clamp(a, Vector2.Zero, Vector2.One)));
            P("v2 Reflect", V(Vector2.Reflect(a, Vector2.UnitY)));
            P("v2 SmoothStep", V(Vector2.SmoothStep(a, b, 0.4f)));
            P("v2 CatmullRom", V(Vector2.CatmullRom(a, b, Vector2.One, Vector2.UnitX, 0.5f)));
            P("v2 Transform", V(Vector2.Transform(a, Matrix.CreateRotationZ(0.5f) * Matrix.CreateTranslation(2f, 3f, 0f))));
            P("v2 TransformNormal", V(Vector2.TransformNormal(a, Matrix.CreateScale(2f))));
            P("v2 Transform(q)", V(Vector2.Transform(a, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.7f))));
            P("v2 ==", B(a == new Vector2(3f, -4f)));
            P("v2 Zero/One/UnitX", V(Vector2.Zero) + V(Vector2.One) + V(Vector2.UnitX));

            // --- Vector3
            var c = new Vector3(1f, 2f, 3f);
            var d = new Vector3(-2f, 0.5f, 4f);
            P("v3 Cross", V(Vector3.Cross(c, d)));
            P("v3 Dot", F(Vector3.Dot(c, d)));
            P("v3 Normalize", V(Vector3.Normalize(c)));
            P("v3 Length", F(c.Length()));
            P("v3 Distance", F(Vector3.Distance(c, d)));
            P("v3 Transform", V(Vector3.Transform(c, Matrix.CreateRotationY(1.2f))));
            P("v3 TransformNormal", V(Vector3.TransformNormal(c, Matrix.CreateRotationX(-0.4f))));
            P("v3 Transform(q)", V(Vector3.Transform(c, Quaternion.CreateFromYawPitchRoll(0.3f, 0.2f, 0.1f))));
            P("v3 Reflect", V(Vector3.Reflect(c, Vector3.Up)));
            P("v3 Lerp", V(Vector3.Lerp(c, d, 0.75f)));
            P("v3 dirs", V(Vector3.Up) + V(Vector3.Forward) + V(Vector3.Right));

            // --- Vector4
            var e = new Vector4(1f, 2f, 3f, 1f);
            P("v4 Transform", V(Vector4.Transform(e, Matrix.CreateTranslation(1f, 2f, 3f))));
            P("v4 Normalize", V(Vector4.Normalize(e)));

            // --- Matrix
            var m1 = Matrix.CreateRotationZ(0.3f) * Matrix.CreateScale(2f, 3f, 1f) * Matrix.CreateTranslation(5f, -1f, 2f);
            P("m Identity", M(Matrix.Identity));
            P("m composed", M(m1));
            P("m Invert", M(Matrix.Invert(m1)));
            P("m Transpose", M(Matrix.Transpose(m1)));
            P("m Determinant", F(m1.Determinant()));
            P("m LookAt", M(Matrix.CreateLookAt(new Vector3(0f, 5f, 10f), Vector3.Zero, Vector3.Up)));
            P("m Perspective", M(Matrix.CreatePerspectiveFieldOfView(MathHelper.PiOver4, 4f / 3f, 1f, 1000f)));
            P("m Ortho", M(Matrix.CreateOrthographicOffCenter(0f, 800f, 480f, 0f, 0f, 1f)));
            P("m RotationX", M(Matrix.CreateRotationX(0.8f)));
            P("m RotationY", M(Matrix.CreateRotationY(-0.6f)));
            P("m FromAxisAngle", M(Matrix.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1f, 1f, 0f)), 1f)));
            P("m FromQuaternion", M(Matrix.CreateFromQuaternion(Quaternion.CreateFromYawPitchRoll(0.5f, -0.2f, 0.9f))));
            P("m FromYawPitchRoll", M(Matrix.CreateFromYawPitchRoll(0.5f, -0.2f, 0.9f)));
            P("m World", M(Matrix.CreateWorld(new Vector3(1f, 2f, 3f), Vector3.Forward, Vector3.Up)));
            P("m Lerp", M(Matrix.Lerp(Matrix.Identity, m1, 0.5f)));
            P("m props", V(m1.Translation) + V(m1.Up) + V(m1.Forward) + V(m1.Right));
            Vector3 scale, trans; Quaternion rot;
            bool ok = m1.Decompose(out scale, out rot, out trans);
            P("m Decompose", B(ok) + V(scale) + Q(rot) + V(trans));

            // --- Quaternion
            var q1 = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.9f);
            var q2 = Quaternion.CreateFromYawPitchRoll(1.1f, 0.4f, -0.3f);
            P("q mul", Q(q1 * q2));
            P("q Slerp", Q(Quaternion.Slerp(q1, q2, 0.35f)));
            P("q Lerp", Q(Quaternion.Lerp(q1, q2, 0.35f)));
            P("q Normalize", Q(Quaternion.Normalize(new Quaternion(1f, 2f, 3f, 4f))));
            P("q Inverse", Q(Quaternion.Inverse(q2)));
            P("q FromMatrix", Q(Quaternion.CreateFromRotationMatrix(Matrix.CreateRotationX(0.7f) * Matrix.CreateRotationZ(0.2f))));

            // --- Rectangle / Point
            var r1 = new Rectangle(10, 20, 30, 40);
            var r2 = new Rectangle(25, 50, 30, 30);
            P("r Intersects", B(r1.Intersects(r2)));
            P("r Intersect", R(Rectangle.Intersect(r1, r2)));
            P("r Union", R(Rectangle.Union(r1, r2)));
            P("r Contains(pt)", B(r1.Contains(new Point(39, 59))) + B(r1.Contains(new Point(40, 60))));
            P("r Contains(v2)", B(r1.Contains(new Vector2(10f, 20f))));
            P("r Contains(r)", B(r1.Contains(new Rectangle(15, 25, 5, 5))));
            P("r edges", r1.Left.ToString() + " " + r1.Right.ToString() + " " + r1.Top.ToString() + " " + r1.Bottom.ToString());
            P("r Center", r1.Center.X.ToString() + "," + r1.Center.Y.ToString());
            var r3 = r1; r3.Inflate(2, 3); P("r Inflate", R(r3));
            var r4 = r1; r4.Offset(-5, 5); P("r Offset", R(r4));
            P("r IsEmpty", B(Rectangle.Empty.IsEmpty) + B(r1.IsEmpty));
            P("p +", (new Point(3, 4) + new Point(1, -2)).X.ToString());

            // --- Color
            P("c int", C(new Color(300, 128, -5)));
            P("c int a", C(new Color(10, 20, 30, 40)));
            P("c float", C(new Color(0.5f, 0.25f, 1.2f)));
            P("c float a", C(new Color(0.1f, 0.2f, 0.3f, 0.4f)));
            P("c *", C(Color.CornflowerBlue * 0.5f));
            P("c Lerp", C(Color.Lerp(Color.Red, Color.Blue, 0.3f)));
            P("c FromNonPremultiplied", C(Color.FromNonPremultiplied(200, 100, 50, 128)));
            P("c Packed", Color.Orange.PackedValue.ToString());
            P("c named", C(Color.Green) + C(Color.Transparent) + C(Color.TransparentBlack) + C(Color.DarkGray) + C(Color.Violet));
            P("c ToVector3", V(Color.Orange.ToVector3()));
            P("c ToVector4", V(new Color(10, 200, 30, 128).ToVector4()));

            // --- bounding volumes
            var box = new BoundingBox(new Vector3(-1f, -1f, -1f), new Vector3(1f, 2f, 3f));
            var sphere = new BoundingSphere(new Vector3(2f, 0f, 0f), 1.5f);
            P("bb Intersects(bs)", B(box.Intersects(sphere)));
            P("bb Contains(pt)", ((int)box.Contains(new Vector3(0f, 0f, 0f))).ToString());
            P("bs Contains(bb)", ((int)sphere.Contains(box)).ToString());
            var ray = new Ray(new Vector3(0f, 0f, -10f), Vector3.Backward);
            float? hit = ray.Intersects(box);
            P("ray Intersects(bb)", hit.HasValue ? F(hit.Value) : "null");
            var plane = new Plane(Vector3.Up, -1f);
            P("plane Dot", F(plane.DotCoordinate(new Vector3(0f, 3f, 0f))));
            P("plane Intersects(bs)", ((int)plane.Intersects(sphere)).ToString());

            // --- enum names (ToString, [Flags] combinations, values without a name, Equals)
            P("enum", box.Contains(new Vector3(0f, 0f, 0f)) + " " + PlaneIntersectionType.Back);
            P("enum flags", (Microsoft.Xna.Framework.Graphics.SpriteEffects.FlipHorizontally | Microsoft.Xna.Framework.Graphics.SpriteEffects.FlipVertically) + " " + Microsoft.Xna.Framework.Graphics.SpriteEffects.None);
            P("enum unnamed", ((ContainmentType)7) + " " + ((Microsoft.Xna.Framework.Graphics.SpriteEffects)4));
            P("enum buttons", (Microsoft.Xna.Framework.Input.Buttons.A | Microsoft.Xna.Framework.Input.Buttons.Back) + " " + Microsoft.Xna.Framework.Input.Buttons.DPadUp);
            object e1 = ContainmentType.Intersects, e2 = ContainmentType.Intersects, e3 = ContainmentType.Disjoint;
            // --- casts to array types (IL2C fix 69)
            object ints = new int[] { 4, 5, 6 };
            string castText;
            try { castText = ((float[])ints).Length.ToString(); } catch (InvalidCastException) { castText = "InvalidCast"; }
            P("array casts", B(ints is int[]) + B(ints is float[]) + B((ints as string[]) == null) + ((int[])ints)[2] + castText + B(Unbox<int[]>(ints) != null));
            // --- arrays of arrays (IL2C fix 70)
            var jagged = new int[3][];
            for (int i = 0; i < jagged.Length; i++) { jagged[i] = new int[i + 1]; jagged[i][i] = i * 10; }
            var listOfArrays = new System.Collections.Generic.List<string[]>();
            listOfArrays.Add(new[] { "a", "b" });
            listOfArrays.Add(new string[0]);
            P("jagged", jagged[2][2] + " " + jagged[1].Length + " " + listOfArrays.Count + " " + listOfArrays[0][1] + listOfArrays[1].Length);
            // --- type names (GetType().Name and friends)
            object[] things = { new Vector3(1, 2, 3), 5, "text", ContainmentType.Disjoint, new Nested(), new System.Collections.Generic.List<int>(), new System.Collections.Generic.Dictionary<string, Nested>() };
            var names = new System.Text.StringBuilder();
            foreach (var thing in things) names.Append(thing.GetType().Name).Append(' ');
            P("type names", names.ToString().Trim());
            P("type namespaces", new Nested().GetType().Namespace + " " + 5.GetType().Namespace + " " + new System.Collections.Generic.List<int>().GetType().Namespace);
            P("type full names", new Nested().GetType().FullName + " " + typeof(Vector3).FullName + " " + typeof(Nested).ToString());
            P("enum Equals", B(e1.Equals(e2)) + B(e1.Equals(e3)) + B(e1.Equals(2)) + B(e1.GetHashCode() == e2.GetHashCode()));
            return 0;
        }
    }
}
