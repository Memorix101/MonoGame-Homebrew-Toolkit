using System.Runtime.InteropServices;

namespace Poc
{
    // Value type with a method: checks struct layout, by-value copies and instance calls on structs.
    public struct Vec2
    {
        public float X;
        public float Y;

        public Vec2(float x, float y) { X = x; Y = y; }

        public Vec2 Add(Vec2 o) { return new Vec2(X + o.X, Y + o.Y); }

        public float Dot(Vec2 o) { return X * o.X + Y * o.Y; }
    }

    // Class hierarchy with a virtual method: checks object allocation, vtables and dispatch.
    public class Shape
    {
        public Vec2 Position;

        public Shape(Vec2 position) { Position = position; }

        public virtual int Area() { return 0; }
    }

    public class Rect : Shape
    {
        private readonly int w, h;

        public Rect(Vec2 position, int w, int h) : base(position) { this.w = w; this.h = h; }

        public override int Area() { return w * h; }
    }

    public class Square : Rect
    {
        public Square(Vec2 position, int size) : base(position, size, size) { }
    }

    public static class Native
    {
        // P/Invoke into the C side. "__Internal" means: statically linked, no dynamic loading.
        [DllImport("__Internal")]
        public static extern void mgrt_poc_print(int tag, int value);

        [DllImport("__Internal")]
        public static extern float mgrt_poc_scale(float value);
    }

    public static class Program
    {
        public static int Main()
        {
            Shape[] shapes = new Shape[3];
            shapes[0] = new Shape(new Vec2(1, 2));
            shapes[1] = new Rect(new Vec2(3, 4), 5, 6);
            shapes[2] = new Square(new Vec2(5, 6), 7);

            int total = 0;
            Vec2 sum = new Vec2(0, 0);
            for (int i = 0; i < shapes.Length; i++)
            {
                int a = shapes[i].Area();   // virtual dispatch
                Native.mgrt_poc_print(i, a);
                total += a;
                sum = sum.Add(shapes[i].Position);
            }

            Native.mgrt_poc_print(100, total);                                  // expect 0 + 30 + 49 = 79
            Native.mgrt_poc_print(101, (int)sum.Dot(new Vec2(1, 1)));            // expect 9 + 12 = 21
            Native.mgrt_poc_print(102, (int)Native.mgrt_poc_scale(sum.X));         // expect 9 * 2.5 = 22
            return total == 79 ? 0 : 1;
        }
    }
}
