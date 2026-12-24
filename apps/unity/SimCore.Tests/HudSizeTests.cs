// The speedometer and the buttons on many screens: bigger in real life on a computer, smaller on a phone, never too
// small for a thumb and never on top of each other.
using System;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static void HudSizeTests()
        {
            var screens = new[]
            {   // name, width, height, dpi, phone
                Tuple.Create("phone 20:9", 2400, 1080, 420, true), Tuple.Create("phone with notch", 2556, 1179, 460, true),
                Tuple.Create("small phone 16:9", 1334, 750, 326, true), Tuple.Create("cheap phone", 1600, 720, 270, true),
                Tuple.Create("tablet 4:3", 2048, 1536, 264, true), Tuple.Create("laptop", 1366, 768, 112, false),
                Tuple.Create("computer 1080p", 1920, 1080, 96, false), Tuple.Create("computer 1440p", 2560, 1440, 109, false),
                Tuple.Create("computer 4K", 3840, 2160, 144, false), Tuple.Create("small window", 1024, 768, 96, false),
            };
            foreach (var s in screens)
                foreach (double choice in new[] { 0.85, 1.0, 1.2 })
                {
                    double w = s.Item2, h = s.Item3, mm = HudSize.PixelsPerMm(s.Item4, w, h, s.Item5);
                    double b = HudSize.ButtonUnit(w, h, mm, choice), side = 3.3 * b, room = w - 2 * side;   // TouchControls: steering 3.0 units + air
                    double d = HudSize.Dial(w, h, mm, room);
                    string at = "hud size, " + s.Item1 + " x" + choice + ": ";
                    Ok(room > 0 && 1.36 * d + 3 * HudSize.MenuUnit(w, h, mm) <= room + 0.6 * b, at + "dial, sign and the instructor's words fit between steering and pedals");
                    Ok(0.85 * b / mm >= 7, at + "the accelerator is wide enough for a thumb");
                    Ok((0.6 + 0.3) * b / mm >= 7, at + "the blinkers with their margin are high enough for a thumb");
                    Ok(d / mm >= 10, at + "the dial can be read");
                    Ok(1.75 * b <= h * 0.36, at + "the pedal leaves the road in sight");
                }
            double pc = HudSize.PixelsPerMm(96, 1920, 1080, false), ph = HudSize.PixelsPerMm(420, 2400, 1080, true);
            Ok(HudSize.Dial(1920, 1080, pc, 1200) / pc > 2.5 * HudSize.Dial(2400, 1080, ph, 1200) / ph, "hud size: the dial is much bigger on a computer than on a phone");
            Ok(HudSize.Dial(3840, 2160, pc, 2400) > 1.9 * HudSize.Dial(1920, 1080, pc, 1200), "hud size: twice the screen, twice the dial");
            Near(HudSize.PixelsPerMm(0, 2400, 1080, true), 1080 / 65.0, 1e-9, "hud size: a phone that does not tell its dpi is taken as 65 mm across");
        }
    }
}
