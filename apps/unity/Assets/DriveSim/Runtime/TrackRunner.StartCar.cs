// The learner starts the car at the beginning of every lesson (Kirill, 2026-12-24). The steps are SimCore's CarStart; this
// feeds it the pedals and buttons, and says and shows what to do. The town stands still until D is in, as during the
// introduction: the traffic is timed from the moment the car can move.
using System;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class TrackRunner
    {
        CarStart carStart = new CarStart(); bool askedToStart; float crankedAt = -1f;

        /// <summary>Off, Cranking (start button pressed), Park (running), Drive. For the dials, the gear lever and the sound.</summary>
        public CarStartStep CarStep { get { return carStart.Step; } }
        /// <summary>Raised when CarStep changes to Cranking, Park and Drive.</summary>
        public event Action<CarStartStep> CarStepped;
        /// <summary>Seconds since the start button was pressed, through the whole drive; -1 while the engine is off. Unlike the
        /// simulation's clock it runs before the car has moved. Stands still while paused.</summary>
        public float EngineSeconds { get { return crankedAt < 0f ? -1f : clock - crankedAt; } }
        /// <summary>The instructor is waiting for the learner to start the car or choose D.</summary>
        public bool StartingCar { get { return askedToStart && carStart.Step != CarStartStep.Drive; } }

        /// <summary>Engine off and in P, for a new lesson.</summary>
        void ParkCar() { carStart = new CarStart(); askedToStart = false; crankedAt = -1f; ShowCarStep(); }

        /// <summary>True when the car still has to be started: the learner is asked to, and the drive waits.</summary>
        bool AskToStart()
        {
            if (carStart.Step == CarStartStep.Drive) return false;
            if (!askedToStart) { askedToStart = true; ShowCarStep(); SayCarStart(); }
            return true;
        }

        void StepCarStart()
        {
            var before = carStart.Step;
            bool enter = Input.GetKeyDown(KeyCode.Return), start = enter, gear = enter || Input.GetKeyDown(KeyCode.D);
            if (Controls != null) { start |= Controls.StartPressed; gear |= Controls.DrivePressed; }
            if (carStart.Do(Time.deltaTime, ReadControls().Brake > 0.01, start, gear)) SayCarStart();
            if (carStart.Step != before) CarStepChanged();
        }

        void CarStepChanged()
        {
            if (carStart.Step == CarStartStep.Cranking) crankedAt = clock;
            ShowCarStep();
            Debug.Log("Car: " + carStart.Step);
            if (CarStepped != null) CarStepped(carStart.Step);
            if (carStart.Step == CarStartStep.Drive) SetOff();
        }

        /// <summary>For tests and pictures: running and in D, without the learner.</summary>
        public void SkipCarStart()
        {
            if (!StartingCar) return;
            if (crankedAt < 0f) crankedAt = clock;
            carStart.Skip(); CarStepChanged();
        }

        void ShowCarStep() { if (Controls != null) { Controls.CarStep = carStart.Step; Controls.AskingToStart = StartingCar; } }

        void SayCarStart()
        {
            string text = CarStart.Line(carStart.Asking, Language != "en");
            Debug.Log("[Instructor] " + text);
            if (InstructorSaid != null) InstructorSaid(new LessonEvent { Kind = LessonEventKind.Intro, StepId = carStart.Asking }, text);
        }
    }
}
