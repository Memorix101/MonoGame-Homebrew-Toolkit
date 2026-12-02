// Microsoft.Xna.Framework.Input.Keyboard and KeyboardState (MonoGame 3.5 API).
// The state is a snapshot of the 256 key values as bits.

namespace Microsoft.Xna.Framework.Input
{
    public static class Keyboard
    {
        public static KeyboardState GetState()
        {
            return new KeyboardState(
                Native.mgrt_core_keys(0), Native.mgrt_core_keys(1), Native.mgrt_core_keys(2), Native.mgrt_core_keys(3),
                Native.mgrt_core_keys(4), Native.mgrt_core_keys(5), Native.mgrt_core_keys(6), Native.mgrt_core_keys(7));
        }

        public static KeyboardState GetState(PlayerIndex playerIndex) { return GetState(); }
    }

    public struct KeyboardState
    {
        private uint k0, k1, k2, k3, k4, k5, k6, k7;

        internal KeyboardState(uint k0, uint k1, uint k2, uint k3, uint k4, uint k5, uint k6, uint k7)
        {
            this.k0 = k0; this.k1 = k1; this.k2 = k2; this.k3 = k3;
            this.k4 = k4; this.k5 = k5; this.k6 = k6; this.k7 = k7;
        }

        public KeyboardState(params Keys[] keys)
        {
            k0 = k1 = k2 = k3 = k4 = k5 = k6 = k7 = 0;
            if (keys == null) return;
            for (int i = 0; i < keys.Length; i++) Set((int)keys[i]);
        }

        private void Set(int key)
        {
            uint bit = 1u << (key & 31);
            switch ((key >> 5) & 7)
            {
                case 0: k0 |= bit; break;
                case 1: k1 |= bit; break;
                case 2: k2 |= bit; break;
                case 3: k3 |= bit; break;
                case 4: k4 |= bit; break;
                case 5: k5 |= bit; break;
                case 6: k6 |= bit; break;
                default: k7 |= bit; break;
            }
        }

        private uint Word(int key)
        {
            switch ((key >> 5) & 7)
            {
                case 0: return k0;
                case 1: return k1;
                case 2: return k2;
                case 3: return k3;
                case 4: return k4;
                case 5: return k5;
                case 6: return k6;
                default: return k7;
            }
        }

        public bool IsKeyDown(Keys key) { return (Word((int)key) & (1u << ((int)key & 31))) != 0; }
        public bool IsKeyUp(Keys key) { return !IsKeyDown(key); }

        public KeyState this[Keys key] { get { return IsKeyDown(key) ? KeyState.Down : KeyState.Up; } }

        // MonoGame 3.5: the held keys in ascending order of their values.
        public Keys[] GetPressedKeys()
        {
            int count = 0;
            for (int key = 0; key < 256; key++)
                if ((Word(key) & (1u << (key & 31))) != 0) count++;
            var keys = new Keys[count];
            int n = 0;
            for (int key = 0; key < 256; key++)
                if ((Word(key) & (1u << (key & 31))) != 0) keys[n++] = (Keys)key;
            return keys;
        }

        public static bool operator ==(KeyboardState a, KeyboardState b)
        {
            return a.k0 == b.k0 && a.k1 == b.k1 && a.k2 == b.k2 && a.k3 == b.k3 &&
                   a.k4 == b.k4 && a.k5 == b.k5 && a.k6 == b.k6 && a.k7 == b.k7;
        }

        public static bool operator !=(KeyboardState a, KeyboardState b) { return !(a == b); }
        public override bool Equals(object obj) { return obj is KeyboardState && this == (KeyboardState)obj; }
        public override int GetHashCode() { return (int)(k0 ^ k1 ^ k2 ^ k3 ^ k4 ^ k5 ^ k6 ^ k7); }
    }
}
