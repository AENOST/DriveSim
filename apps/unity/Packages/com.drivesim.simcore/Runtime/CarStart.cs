// Starting the car, as in an automatic with a start button (Kirill, 2026-12-24: "press this button to start the car. Turn on
// the drive gear and let's go"): foot on the brake, the start button, D. Every lesson begins with it, and nothing goes on
// until the learner has done each step.
//
// The brake counts as held from the first press until D is in. On a computer the same mouse, and on a phone often the same
// thumb, has to press the next button too.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public enum CarStartStep { Off, Cranking, Park, Drive }

    public sealed class CarStart
    {
        /// <summary>From the start button until the engine runs evenly and the next step is asked for.</summary>
        public const double CrankS = 1.2;

        // What the instructor says: clip keys.
        public const string AskStart = "start-car", AskBrake = "start-brake", AskGear = "start-gear";
        public static readonly string[] Keys = { AskStart, AskBrake, AskGear };

        public CarStartStep Step { get; private set; }
        public bool FootOnBrake { get; private set; }
        /// <summary>The line that asks for the step the learner is at. Null when there is nothing to do.</summary>
        public string Asking { get; private set; }
        double cranked;

        public CarStart() { Asking = AskStart; }

        /// <summary>True when the instructor has something new to ask for (Asking).</summary>
        public bool Do(double dt, bool brake, bool startButton, bool gearButton)
        {
            if (Step == CarStartStep.Drive) return false;
            if (brake) FootOnBrake = true;
            switch (Step)
            {
                case CarStartStep.Off:
                    if (!startButton) return false;
                    if (!FootOnBrake) { bool said = Asking == AskBrake; Asking = AskBrake; return !said; }
                    Step = CarStartStep.Cranking; Asking = null;
                    return false;
                case CarStartStep.Cranking:
                    cranked += dt;
                    if (cranked < CrankS) return false;
                    Step = CarStartStep.Park; Asking = AskGear;
                    return true;
                default:
                    if (gearButton) Skip();
                    return false;
            }
        }

        /// <summary>Started and in D at once, for tests and pictures.</summary>
        public void Skip() { Step = CarStartStep.Drive; Asking = null; FootOnBrake = false; }

        public static string Line(string key, bool sv)
        {
            switch (key)
            {
                case AskStart: return sv ? "Håll foten på bromsen och tryck på startknappen." : "Keep your foot on the brake and press the start button.";
                case AskBrake: return sv ? "Trampa på bromsen först, annars startar inte bilen." : "Press the brake first, or the car won't start.";
                case AskGear: return sv ? "Nu är motorn igång. Lägg i D." : "The engine is running. Now put it in D.";
            }
            throw new ArgumentException("no such line: " + key);
        }
    }
}
