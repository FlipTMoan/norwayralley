namespace Rally.Core
{
    /// <summary>
    /// The on-screen touch buttons (Hud.uxml #touchControls: ◀ ▶ BRAKE GAS DRIFT, or BRAKE DRIFT · GAS with tilt steering), written by the HUD and read by
    /// the car's input next to the keyboard and gamepad. A static because there is one screen and one local car.
    /// </summary>
    public static class TouchInput
    {
        public static bool Left, Right, Throttle, Brake, Handbrake;
        /// <summary>SETTINGS > STEERING: TILT, −1..1 from the phone's roll (Core/TiltSteer, GameController.Tilt); 0 with BUTTONS.</summary>
        public static float TiltSteer;
        public static void Release() { Left = Right = Throttle = Brake = Handbrake = false; }
    }
}
