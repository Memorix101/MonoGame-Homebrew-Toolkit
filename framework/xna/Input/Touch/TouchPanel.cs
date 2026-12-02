// Microsoft.Xna.Framework.Input.Touch (MonoGame 3.5 API, subset). None of the target
// platforms has a touch screen: TouchPanel reports no touches and no capabilities, as MonoGame
// does on a desktop without one. Gestures are never available.

using System;

namespace Microsoft.Xna.Framework.Input.Touch
{
    public enum TouchLocationState
    {
        Invalid = 0,
        Moved = 1,
        Pressed = 2,
        Released = 3,
    }

    [Flags]
    public enum GestureType
    {
        None = 0,
        Tap = 1,
        DragComplete = 2,
        Flick = 4,
        FreeDrag = 8,
        Hold = 16,
        HorizontalDrag = 32,
        Pinch = 64,
        PinchComplete = 128,
        DoubleTap = 256,
        VerticalDrag = 512,
    }

    public struct TouchLocation : IEquatable<TouchLocation>
    {
        private readonly int _id;
        private readonly Vector2 _position;
        private readonly TouchLocationState _state;

        public TouchLocation(int id, TouchLocationState state, Vector2 position)
        {
            _id = id;
            _state = state;
            _position = position;
        }

        public int Id { get { return _id; } }
        public Vector2 Position { get { return _position; } }
        public float Pressure { get { return 0.0f; } }
        public TouchLocationState State { get { return _state; } }

        public bool TryGetPreviousLocation(out TouchLocation aPreviousLocation)
        {
            aPreviousLocation = new TouchLocation();
            return false;
        }

        public bool Equals(TouchLocation other)
        {
            return _id == other._id && _position == other._position && _state == other._state;
        }

        public override bool Equals(object obj)
        {
            return obj is TouchLocation && Equals((TouchLocation)obj);
        }

        public override int GetHashCode() { return _id; }

        public static bool operator ==(TouchLocation a, TouchLocation b) { return a.Equals(b); }
        public static bool operator !=(TouchLocation a, TouchLocation b) { return !a.Equals(b); }
    }

    public struct TouchCollection
    {
        private readonly TouchLocation[] _collection;

        public TouchCollection(TouchLocation[] touches)
        {
            if (touches == null) throw new ArgumentNullException("touches");
            _collection = touches;
        }

        private TouchLocation[] Items { get { return _collection ?? EmptyLocationArray; } }
        private static readonly TouchLocation[] EmptyLocationArray = new TouchLocation[0];

        public bool IsConnected { get { return false; } }
        public bool IsReadOnly { get { return true; } }
        public int Count { get { return Items.Length; } }

        public TouchLocation this[int index]
        {
            get { return Items[index]; }
            set { throw new NotSupportedException(); }
        }

        public bool FindById(int id, out TouchLocation touchLocation)
        {
            var items = Items;
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Id == id)
                {
                    touchLocation = items[i];
                    return true;
                }
            }
            touchLocation = default(TouchLocation);
            return false;
        }

        public bool Contains(TouchLocation item)
        {
            var items = Items;
            for (int i = 0; i < items.Length; i++)
                if (items[i] == item) return true;
            return false;
        }

        public int IndexOf(TouchLocation item)
        {
            var items = Items;
            for (int i = 0; i < items.Length; i++)
                if (items[i] == item) return i;
            return -1;
        }

        public Enumerator GetEnumerator() { return new Enumerator(this); }

        public struct Enumerator
        {
            private readonly TouchCollection _collection;
            private int _position;

            internal Enumerator(TouchCollection collection)
            {
                _collection = collection;
                _position = -1;
            }

            public TouchLocation Current { get { return _collection[_position]; } }

            public bool MoveNext()
            {
                _position++;
                return _position < _collection.Count;
            }

            public void Dispose() { }

            public void Reset() { _position = -1; }
        }
    }

    public struct TouchPanelCapabilities
    {
        public bool IsConnected { get { return false; } }
        public int MaximumTouchCount { get { return 0; } }
    }

    public struct GestureSample
    {
        public GestureType GestureType { get { return GestureType.None; } }
        public TimeSpan Timestamp { get { return TimeSpan.Zero; } }
        public Vector2 Position { get { return Vector2.Zero; } }
        public Vector2 Position2 { get { return Vector2.Zero; } }
        public Vector2 Delta { get { return Vector2.Zero; } }
        public Vector2 Delta2 { get { return Vector2.Zero; } }
    }

    public static class TouchPanel
    {
        public static TouchCollection GetState() { return new TouchCollection(new TouchLocation[0]); }

        public static TouchPanelCapabilities GetCapabilities() { return new TouchPanelCapabilities(); }

        public static int DisplayWidth { get; set; }
        public static int DisplayHeight { get; set; }
        public static DisplayOrientation DisplayOrientation { get; set; }
        public static GestureType EnabledGestures { get; set; }
        public static bool EnableMouseTouchPoint { get; set; }
        public static bool EnableMouseGestures { get; set; }
        public static IntPtr WindowHandle { get; set; }
        public static bool IsGestureAvailable { get { return false; } }

        public static GestureSample ReadGesture()
        {
            throw new InvalidOperationException("No gesture is available.");
        }
    }
}
