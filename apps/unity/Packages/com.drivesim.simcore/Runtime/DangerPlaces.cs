// The danger drives share one way in: whatever the drive asks for (HiddenPeople, ChildrenNear, StandingBus) is placed here.
// A drive may ask for several kinds. Then the learner is not told which, and no two places are near each other: one thing
// to spot at a time, and what is spotted at one place says nothing about the next.
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public static class DangerPlaces
    {
        /// <summary>Between two places of different kinds, in metres. A teaching choice.</summary>
        public const double ApartM = 60;

        /// <summary>Places what the drive asks for, on its own track; before the route is planned and the Simulation is made. Returns
        /// the town's solid things with the vans and the buses, for Simulation.SetObstacles; the town's own when there are none.</summary>
        public static IList<Obstacle> Place(Track t, uint seed, IList<Obstacle> solids = null)
        {
            // The kind with the fewest places first.
            if (t.BusFactId != null) { StandingBuses.Place(t, seed, solids); solids = StandingBuses.Solids(t, solids); }
            if (t.HiddenFactId != null) { HiddenPeople.Park(t, seed, solids); solids = HiddenPeople.Solids(t, solids); }
            if (t.ChildrenFactId != null) ChildrenNear.Place(t, seed, solids);
            return solids;
        }

        /// <summary>Is there already a van or a bus near here, on either side of the road?</summary>
        internal static bool Taken(Track t, Vec2 inLane)
        {
            return (t.Buses != null && t.Buses.Exists(b => Vec2.Distance(b.InLane, inLane) < ApartM))
                || (t.ParkedVans != null && t.ParkedVans.Exists(v => Vec2.Distance(v.InLane, inLane) < ApartM));
        }
    }
}
