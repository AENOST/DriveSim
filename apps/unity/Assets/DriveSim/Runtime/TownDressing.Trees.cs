// Which tree or plant grows where (Kirill, 2026-12-23: "make the trees look more realistic"). What they look like is
// SwedishTree.cs. They are drawn with the houses: plainly for the whole town, in detail for the squares near the camera
// (TownDressing.Houses.cs). Positions, trunks and what the car can hit are the same as before.
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class TownDressing
    {
        [Tooltip("Birches, lindens, pines, spruces and garden plants built in code (SwedishTree.cs). Off = the low-poly models, as before 2026-12-23.")]
        public bool RealTrees = true;

        // In the order of GardenBits: two bushes, flowers, grass, a plant.
        static readonly Green[] GardenGreens = { Green.Lilac, Green.Spirea, Green.Rose, Green.Grass, Green.Rose };
        static readonly float[] GardenHeights = { 1.9f, 1.2f, 1.0f, 0.55f, 0.8f };

        bool RealTree(Vector2 p, float scale, int where)
        {
            if (!RealTrees) return false;
            // Three draws, as many as ModelTree makes: the switch does not move the houses.
            double k = rng.NextDouble(); int seed = rng.Next(); float grow = 0.92f + 0.16f * (float)rng.NextDouble();
            Green g = where == 0 ? (k < 0.5 ? Green.Birch : Green.Linden)
                    : where == 1 ? (k < 0.45 ? Green.Birch : k < 0.7 ? Green.Linden : k < 0.85 ? Green.Pine : Green.Spruce)
                    : (k < 0.36 ? Green.Birch : k < 0.7 ? Green.Spruce : Green.Pine);
            float h = (g == Green.Linden ? 7.2f : g == Green.Birch ? 8.6f : g == Green.Spruce ? 9.5f : 10.5f) * scale * grow;
            modelTrees++;
            SquareAt(p).Extras.Add(new Lot { Extra = 4, Green = g, P = p, W = h, Seed = seed });
            return true;
        }

        /// <summary>A bush, flowers or a tuft of grass, h high. Not solid.</summary>
        bool Plant(Vector2 p, Green g, float h)
        {
            if (!RealTrees) return false;
            modelBits++;
            SquareAt(p).Extras.Add(new Lot { Extra = 4, Green = g, P = p, W = h * (0.85f + 0.3f * (float)rng.NextDouble()), Seed = Mathf.Abs(Hash(p.x + ":" + p.y)) });
            return true;
        }
    }
}
