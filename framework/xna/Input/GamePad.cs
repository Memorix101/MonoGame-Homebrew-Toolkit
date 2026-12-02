// Microsoft.Xna.Framework.Input.GamePad and its state types (MonoGame 3.5 API).
//
// Dead zones as in XNA: GetState(index) uses IndependentAxes with 7849/32767 for the left
// and 8689/32767 for the right stick; values inside are 0, the rest is rescaled to 0..1.
// The virtual buttons for sticks and triggers (LeftThumbstickLeft, LeftTrigger, ...) are set
// when the value after the dead zone points that way, triggers above 30/255.
// TODO (milestone 4): check against MonoGame's GamePadState/GamePadThumbSticks in detail.

namespace Microsoft.Xna.Framework.Input
{
    public static class GamePad
    {
        private const float LeftDeadZone = 7849f / 32767f;
        private const float RightDeadZone = 8689f / 32767f;
        private const float TriggerThreshold = 30f / 255f;

        public static GamePadState GetState(PlayerIndex playerIndex)
        {
            return GetState((int)playerIndex, GamePadDeadZone.IndependentAxes);
        }

        public static GamePadState GetState(int index) { return GetState(index, GamePadDeadZone.IndependentAxes); }

        public static GamePadState GetState(PlayerIndex playerIndex, GamePadDeadZone deadZoneMode)
        {
            return GetState((int)playerIndex, deadZoneMode);
        }

        public static GamePadState GetState(int index, GamePadDeadZone deadZoneMode)
        {
            if (Native.mgrt_core_pad_connected(index) == 0) return GamePadState.Default;

            uint raw = Native.mgrt_core_pad_buttons(index);
            bool independent = deadZoneMode == GamePadDeadZone.IndependentAxes;
            var left = new Vector2(
                DeadZone(Native.mgrt_core_pad_axis(index, 0), independent ? LeftDeadZone : 0f),
                DeadZone(Native.mgrt_core_pad_axis(index, 1), independent ? LeftDeadZone : 0f));
            var right = new Vector2(
                DeadZone(Native.mgrt_core_pad_axis(index, 2), independent ? RightDeadZone : 0f),
                DeadZone(Native.mgrt_core_pad_axis(index, 3), independent ? RightDeadZone : 0f));
            float lt = Native.mgrt_core_pad_axis(index, 4);
            float rt = Native.mgrt_core_pad_axis(index, 5);

            var buttons = (Buttons)raw;
            if (left.X < 0) buttons |= Buttons.LeftThumbstickLeft;
            if (left.X > 0) buttons |= Buttons.LeftThumbstickRight;
            if (left.Y < 0) buttons |= Buttons.LeftThumbstickDown;
            if (left.Y > 0) buttons |= Buttons.LeftThumbstickUp;
            if (right.X < 0) buttons |= Buttons.RightThumbstickLeft;
            if (right.X > 0) buttons |= Buttons.RightThumbstickRight;
            if (right.Y < 0) buttons |= Buttons.RightThumbstickDown;
            if (right.Y > 0) buttons |= Buttons.RightThumbstickUp;
            if (lt > TriggerThreshold) buttons |= Buttons.LeftTrigger;
            if (rt > TriggerThreshold) buttons |= Buttons.RightTrigger;

            return new GamePadState(true, buttons, new GamePadThumbSticks(left, right), new GamePadTriggers(lt, rt));
        }

        public static int MaximumGamePadCount { get { return 4; } }

        // The low (left) and high (right) frequency motors, 0..1, until the next call. False
        // when the pad cannot vibrate (the PC build: raylib has no rumble; the Dreamcast: no
        // rumble pack in the controller).
        public static bool SetVibration(PlayerIndex playerIndex, float leftMotor, float rightMotor)
        {
            return SetVibration((int)playerIndex, leftMotor, rightMotor);
        }

        public static bool SetVibration(int index, float leftMotor, float rightMotor)
        {
            if (index < 0 || index > 3) return false;
            return Native.mgrt_core_pad_vibrate(index, leftMotor, rightMotor) != 0;
        }

        public static GamePadCapabilities GetCapabilities(PlayerIndex playerIndex) { return GetCapabilities((int)playerIndex); }

        public static GamePadCapabilities GetCapabilities(int index)
        {
            if (index < 0 || index > 3 || Native.mgrt_core_pad_connected(index) == 0) return new GamePadCapabilities();
            return new GamePadCapabilities((uint)Native.mgrt_core_pad_has(index));
        }

        private static float DeadZone(float value, float deadZone)
        {
            if (value < -deadZone) value += deadZone;
            else if (value > deadZone) value -= deadZone;
            else return 0f;
            value /= 1f - deadZone;
            return value < -1f ? -1f : (value > 1f ? 1f : value);
        }
    }

    public struct GamePadState
    {
        public static readonly GamePadState Default = new GamePadState();

        private readonly Buttons buttons;

        internal GamePadState(bool connected, Buttons buttons, GamePadThumbSticks thumbSticks, GamePadTriggers triggers)
        {
            IsConnected = connected;
            this.buttons = buttons;
            ThumbSticks = thumbSticks;
            Triggers = triggers;
            PacketNumber = 0;
        }

        public GamePadState(GamePadThumbSticks thumbSticks, GamePadTriggers triggers, GamePadButtons buttons, GamePadDPad dPad)
        {
            IsConnected = true;
            this.buttons = buttons.Raw | dPad.Raw;
            ThumbSticks = thumbSticks;
            Triggers = triggers;
            PacketNumber = 0;
        }

        public bool IsConnected { get; private set; }
        public int PacketNumber { get; private set; }
        public GamePadThumbSticks ThumbSticks { get; private set; }
        public GamePadTriggers Triggers { get; private set; }
        public GamePadButtons Buttons { get { return new GamePadButtons(buttons); } }
        public GamePadDPad DPad { get { return new GamePadDPad(buttons); } }

        public bool IsButtonDown(Buttons button) { return (buttons & button) == button; }
        public bool IsButtonUp(Buttons button) { return (buttons & button) != button; }

        public static bool operator ==(GamePadState a, GamePadState b)
        {
            return a.IsConnected == b.IsConnected && a.buttons == b.buttons &&
                   a.ThumbSticks == b.ThumbSticks && a.Triggers == b.Triggers;
        }

        public static bool operator !=(GamePadState a, GamePadState b) { return !(a == b); }
        public override bool Equals(object obj) { return obj is GamePadState && this == (GamePadState)obj; }
        public override int GetHashCode() { return (int)buttons; }
    }

    public struct GamePadButtons
    {
        private readonly Buttons buttons;

        public GamePadButtons(Buttons buttons) { this.buttons = buttons; }

        internal Buttons Raw { get { return buttons & ~(Buttons.DPadUp | Buttons.DPadDown | Buttons.DPadLeft | Buttons.DPadRight); } }

        private ButtonState Get(Buttons b) { return (buttons & b) == b ? ButtonState.Pressed : ButtonState.Released; }

        public ButtonState A { get { return Get(Input.Buttons.A); } }
        public ButtonState B { get { return Get(Input.Buttons.B); } }
        public ButtonState X { get { return Get(Input.Buttons.X); } }
        public ButtonState Y { get { return Get(Input.Buttons.Y); } }
        public ButtonState Start { get { return Get(Input.Buttons.Start); } }
        public ButtonState Back { get { return Get(Input.Buttons.Back); } }
        public ButtonState BigButton { get { return Get(Input.Buttons.BigButton); } }
        public ButtonState LeftShoulder { get { return Get(Input.Buttons.LeftShoulder); } }
        public ButtonState RightShoulder { get { return Get(Input.Buttons.RightShoulder); } }
        public ButtonState LeftStick { get { return Get(Input.Buttons.LeftStick); } }
        public ButtonState RightStick { get { return Get(Input.Buttons.RightStick); } }
    }

    public struct GamePadDPad
    {
        private readonly Buttons buttons;

        internal GamePadDPad(Buttons buttons) { this.buttons = buttons; }

        public GamePadDPad(ButtonState upValue, ButtonState downValue, ButtonState leftValue, ButtonState rightValue)
        {
            var b = (Buttons)0;
            if (upValue == ButtonState.Pressed) b |= Input.Buttons.DPadUp;
            if (downValue == ButtonState.Pressed) b |= Input.Buttons.DPadDown;
            if (leftValue == ButtonState.Pressed) b |= Input.Buttons.DPadLeft;
            if (rightValue == ButtonState.Pressed) b |= Input.Buttons.DPadRight;
            buttons = b;
        }

        internal Buttons Raw { get { return buttons & (Input.Buttons.DPadUp | Input.Buttons.DPadDown | Input.Buttons.DPadLeft | Input.Buttons.DPadRight); } }

        private ButtonState Get(Buttons b) { return (buttons & b) == b ? ButtonState.Pressed : ButtonState.Released; }

        public ButtonState Up { get { return Get(Input.Buttons.DPadUp); } }
        public ButtonState Down { get { return Get(Input.Buttons.DPadDown); } }
        public ButtonState Left { get { return Get(Input.Buttons.DPadLeft); } }
        public ButtonState Right { get { return Get(Input.Buttons.DPadRight); } }
    }

    public struct GamePadThumbSticks
    {
        public GamePadThumbSticks(Vector2 leftPosition, Vector2 rightPosition)
        {
            Left = leftPosition;
            Right = rightPosition;
        }

        public Vector2 Left { get; private set; }
        public Vector2 Right { get; private set; }

        public static bool operator ==(GamePadThumbSticks a, GamePadThumbSticks b)
        {
            return a.Left.X == b.Left.X && a.Left.Y == b.Left.Y && a.Right.X == b.Right.X && a.Right.Y == b.Right.Y;
        }

        public static bool operator !=(GamePadThumbSticks a, GamePadThumbSticks b) { return !(a == b); }
        public override bool Equals(object obj) { return obj is GamePadThumbSticks && this == (GamePadThumbSticks)obj; }
        public override int GetHashCode() { return Left.X.GetHashCode() ^ Right.X.GetHashCode(); }
    }

    public struct GamePadTriggers
    {
        public GamePadTriggers(float leftTrigger, float rightTrigger)
        {
            Left = leftTrigger < 0f ? 0f : (leftTrigger > 1f ? 1f : leftTrigger);
            Right = rightTrigger < 0f ? 0f : (rightTrigger > 1f ? 1f : rightTrigger);
        }

        public float Left { get; private set; }
        public float Right { get; private set; }

        public static bool operator ==(GamePadTriggers a, GamePadTriggers b) { return a.Left == b.Left && a.Right == b.Right; }
        public static bool operator !=(GamePadTriggers a, GamePadTriggers b) { return !(a == b); }
        public override bool Equals(object obj) { return obj is GamePadTriggers && this == (GamePadTriggers)obj; }
        public override int GetHashCode() { return Left.GetHashCode() ^ Right.GetHashCode(); }
    }
}

namespace Microsoft.Xna.Framework.Input
{
    public enum GamePadType
    {
        Unknown = 0,
        GamePad = 1,
        Wheel = 2,
        ArcadeStick = 3,
        FlightStick = 4,
        DancePad = 5,
        Guitar = 6,
        AlternateGuitar = 7,
        DrumKit = 8,
        BigButtonPad = 768,
    }

    // What the pad has: the platform reports the XNA Buttons bits it has (axes and triggers
    // by their virtual buttons) and, in bit 31, whether it can vibrate (one motor on the
    // Dreamcast's rumble pack drives both).
    public struct GamePadCapabilities
    {
        private readonly uint has;

        internal GamePadCapabilities(uint has)
        {
            this.has = has;
            IsConnected = true;
        }

        private bool Has(Buttons b) { return (has & (uint)b) == (uint)b; }

        public bool IsConnected { get; private set; }
        public GamePadType GamePadType { get { return IsConnected ? GamePadType.GamePad : GamePadType.Unknown; } }
        public bool HasAButton { get { return Has(Buttons.A); } }
        public bool HasBButton { get { return Has(Buttons.B); } }
        public bool HasXButton { get { return Has(Buttons.X); } }
        public bool HasYButton { get { return Has(Buttons.Y); } }
        public bool HasBackButton { get { return Has(Buttons.Back); } }
        public bool HasStartButton { get { return Has(Buttons.Start); } }
        public bool HasBigButton { get { return Has(Buttons.BigButton); } }
        public bool HasDPadUpButton { get { return Has(Buttons.DPadUp); } }
        public bool HasDPadDownButton { get { return Has(Buttons.DPadDown); } }
        public bool HasDPadLeftButton { get { return Has(Buttons.DPadLeft); } }
        public bool HasDPadRightButton { get { return Has(Buttons.DPadRight); } }
        public bool HasLeftShoulderButton { get { return Has(Buttons.LeftShoulder); } }
        public bool HasRightShoulderButton { get { return Has(Buttons.RightShoulder); } }
        public bool HasLeftStickButton { get { return Has(Buttons.LeftStick); } }
        public bool HasRightStickButton { get { return Has(Buttons.RightStick); } }
        public bool HasLeftXThumbStick { get { return Has(Buttons.LeftThumbstickLeft | Buttons.LeftThumbstickRight); } }
        public bool HasLeftYThumbStick { get { return Has(Buttons.LeftThumbstickUp | Buttons.LeftThumbstickDown); } }
        public bool HasRightXThumbStick { get { return Has(Buttons.RightThumbstickLeft | Buttons.RightThumbstickRight); } }
        public bool HasRightYThumbStick { get { return Has(Buttons.RightThumbstickUp | Buttons.RightThumbstickDown); } }
        public bool HasLeftTrigger { get { return Has(Buttons.LeftTrigger); } }
        public bool HasRightTrigger { get { return Has(Buttons.RightTrigger); } }
        public bool HasLeftVibrationMotor { get { return (has & 0x80000000u) != 0; } }
        public bool HasRightVibrationMotor { get { return (has & 0x80000000u) != 0; } }
        public bool HasVoiceSupport { get { return false; } }
    }
}
