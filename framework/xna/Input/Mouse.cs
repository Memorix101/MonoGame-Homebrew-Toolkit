// Microsoft.Xna.Framework.Input.Mouse and MouseState (MonoGame 3.5 API).
//
// Positions are back buffer pixels: the runtime undoes its scaling layer (a window smaller
// than the back buffer, the Dreamcast's 640x480 screen), so a game sees what it would see
// with a window of the back buffer's size. The wheel value is the sum since start, 120 per
// notch. PC: the window's mouse. Dreamcast: the maple mouse (left, right and side button as
// the middle one), moved from the middle of the screen; without one the state is empty.

using System;

namespace Microsoft.Xna.Framework.Input
{
    public static class Mouse
    {
        public static IntPtr WindowHandle { get; set; }

        public static MouseState GetState()
        {
            int buttons = Native.mgrt_core_mouse(2);
            return new MouseState(
                Native.mgrt_core_mouse(0), Native.mgrt_core_mouse(1), Native.mgrt_core_mouse(3),
                Button(buttons, 1), Button(buttons, 4), Button(buttons, 2), Button(buttons, 8), Button(buttons, 16),
                Native.mgrt_core_mouse(4));
        }

        public static MouseState GetState(GameWindow window) { return GetState(); }

        public static void SetPosition(int x, int y) { Native.mgrt_core_mouse_set(x, y); }

        private static ButtonState Button(int buttons, int bit)
        {
            return (buttons & bit) != 0 ? ButtonState.Pressed : ButtonState.Released;
        }
    }

    public struct MouseState
    {
        private readonly int _x, _y, _scrollWheelValue, _horizontalScrollWheelValue;
        private readonly ButtonState _left, _middle, _right, _x1, _x2;

        public MouseState(int x, int y, int scrollWheel, ButtonState leftButton, ButtonState middleButton,
                          ButtonState rightButton, ButtonState xButton1, ButtonState xButton2)
            : this(x, y, scrollWheel, leftButton, middleButton, rightButton, xButton1, xButton2, 0)
        {
        }

        public MouseState(int x, int y, int scrollWheel, ButtonState leftButton, ButtonState middleButton,
                          ButtonState rightButton, ButtonState xButton1, ButtonState xButton2, int horizontalScrollWheel)
        {
            _x = x;
            _y = y;
            _scrollWheelValue = scrollWheel;
            _horizontalScrollWheelValue = horizontalScrollWheel;
            _left = leftButton;
            _middle = middleButton;
            _right = rightButton;
            _x1 = xButton1;
            _x2 = xButton2;
        }

        public int X { get { return _x; } }
        public int Y { get { return _y; } }
        public Point Position { get { return new Point(_x, _y); } }
        public ButtonState LeftButton { get { return _left; } }
        public ButtonState MiddleButton { get { return _middle; } }
        public ButtonState RightButton { get { return _right; } }
        public ButtonState XButton1 { get { return _x1; } }
        public ButtonState XButton2 { get { return _x2; } }
        public int ScrollWheelValue { get { return _scrollWheelValue; } }
        public int HorizontalScrollWheelValue { get { return _horizontalScrollWheelValue; } }

        public static bool operator ==(MouseState left, MouseState right)
        {
            return left._x == right._x && left._y == right._y &&
                   left._left == right._left && left._middle == right._middle && left._right == right._right &&
                   left._scrollWheelValue == right._scrollWheelValue &&
                   left._horizontalScrollWheelValue == right._horizontalScrollWheelValue &&
                   left._x1 == right._x1 && left._x2 == right._x2;
        }

        public static bool operator !=(MouseState left, MouseState right) { return !(left == right); }

        public override bool Equals(object obj) { return obj is MouseState && this == (MouseState)obj; }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = _x;
                hash = (hash * 397) ^ _y;
                hash = (hash * 397) ^ _scrollWheelValue;
                hash = (hash * 397) ^ _horizontalScrollWheelValue;
                hash = (hash * 397) ^ (int)_left ^ ((int)_middle << 1) ^ ((int)_right << 2) ^ ((int)_x1 << 3) ^ ((int)_x2 << 4);
                return hash;
            }
        }

        public override string ToString()
        {
            return "[MouseState X=" + _x + ", Y=" + _y + ", Wheel=" + _scrollWheelValue + "]";
        }
    }
}
