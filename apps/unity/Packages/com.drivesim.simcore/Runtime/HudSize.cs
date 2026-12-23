// How big the things on the screen are, from the screen itself (Kirill, 2026-12-23: "it doesn't have like a fixed
// size": bigger on a computer, smaller on a phone). Two rules decide every size, whichever gives more:
//   - a share of the screen, so a big screen gets big dials and buttons;
//   - a smallest size in real millimetres, so on a phone a thumb still hits the pedal and an eye still reads the dial.
// Pixels alone say nothing: a phone has as many as a computer screen, in a tenth of the area.
// Plain maths, no Unity, so SimCore.Tests can check it on many screens.
using System;

namespace DriveSim.Sim
{
    public static class HudSize
    {
        /// <summary>Pixels in a millimetre. A device that does not say (dpi 0) is taken to be an ordinary phone, 65 mm
        /// across its short side, or an ordinary computer screen.</summary>
        public static double PixelsPerMm(double dpi, double w, double h, bool phone)
        {
            if (dpi > 30) return dpi / 25.4;
            return phone ? Math.Min(w, h) / 65.0 : 96 / 25.4;
        }

        /// <summary>The unit menus, the score and the top row are built from: 5 % of the screen, at least 9 mm, never
        /// more than a ninth of the screen (a menu is many units high).</summary>
        public static double MenuUnit(double w, double h, double perMm)
        {
            double side = Math.Min(w, h);
            return Math.Min(Math.Max(40, Math.Max(side * 0.05, perMm * 9.1)), Math.Max(40, side / 9));
        }

        /// <summary>The unit the pedals, steering and blinkers are built from: 9 % of the screen, at least 11 mm, times the
        /// learner's own choice. Never so big that the two sides of the screen meet.</summary>
        public static double ButtonUnit(double w, double h, double perMm, double choice)
        {
            return Math.Min(Math.Max(Math.Min(w, h) * 0.09, perMm * 11) * choice, Math.Min(h * 0.195, w / 7.5));
        }

        /// <summary>The speedometer, across: 21 % of the screen, at least 15 mm, but it must fit in the room between the
        /// steering and the pedals together with the instructor's words.</summary>
        public static double Dial(double w, double h, double perMm, double room)
        {
            return Math.Min(Math.Max(Math.Min(w, h) * 0.21, perMm * 15), Math.Min(h * 0.3, Math.Max(room * 0.36, 60)));
        }
    }
}
