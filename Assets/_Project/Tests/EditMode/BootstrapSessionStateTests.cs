using System;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class BootstrapSessionStateTests
    {
        [Test]
        public void DefaultConfig_HasExpectedValues()
        {
            var config = BootstrapSessionConfig.Default();

            Assert.That(config.SessionId, Is.EqualTo("ZSE-SPRINT0-BOOTSTRAP"));
            Assert.That(config.ZoneName, Is.EqualTo("Map01_Lindenstrasse"));
            Assert.That(config.TargetTickRateHz, Is.EqualTo(20));
            Assert.That(config.MaxPlayers, Is.EqualTo(4));
            Assert.That(config.AutoStartHost, Is.True);
            Assert.That(config.FixedDeltaSeconds, Is.EqualTo(0.05).Within(1e-9));
        }

        [Test]
        public void InvalidConfig_ThrowsValidationExceptions()
        {
            Assert.Throws<ArgumentException>(() => new BootstrapSessionConfig("", "Zone", 20, 4, true));
            Assert.Throws<ArgumentException>(() => new BootstrapSessionConfig("ID", "  ", 20, 4, true));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BootstrapSessionConfig("ID", "Zone", 0, 4, true));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BootstrapSessionConfig("ID", "Zone", 200, 4, true));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BootstrapSessionConfig("ID", "Zone", 20, 0, true));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BootstrapSessionConfig("ID", "Zone", 20, 5, true));
        }

        [Test]
        public void InitialState_IsIdle_AndDoesNotAdvance()
        {
            var state = new BootstrapSessionState(BootstrapSessionConfig.Default());

            Assert.That(state.Phase, Is.EqualTo(BootstrapSessionPhase.Idle));
            Assert.That(state.IsHostActive, Is.False);
            Assert.That(state.ConnectedPlayers, Is.EqualTo(0));
            Assert.That(state.TickCount, Is.EqualTo(0));
            Assert.That(state.AdvanceStep(), Is.False);
            Assert.That(state.AdvanceTime(1.0), Is.EqualTo(0));
            Assert.That(state.TickCount, Is.EqualTo(0));
        }

        [Test]
        public void StartHost_EnablesDeterministicTicking()
        {
            var state = new BootstrapSessionState(BootstrapSessionConfig.Default());

            Assert.That(state.StartHost(), Is.True);
            Assert.That(state.StartHost(), Is.False);
            Assert.That(state.Phase, Is.EqualTo(BootstrapSessionPhase.Running));
            Assert.That(state.IsHostActive, Is.True);
            Assert.That(state.ConnectedPlayers, Is.EqualTo(1));

            int steps = state.AdvanceTime(0.25);

            Assert.That(steps, Is.EqualTo(5));
            Assert.That(state.TickCount, Is.EqualTo(5));
            Assert.That(state.ElapsedSeconds, Is.EqualTo(0.25).Within(1e-9));
        }

        [Test]
        public void AdvanceTime_AccumulatesSubTickRemaindersDeterministically()
        {
            var config = new BootstrapSessionConfig("S1", "Greybox", 20, 4, true);
            var stateA = new BootstrapSessionState(config);
            var stateB = new BootstrapSessionState(config);
            stateA.StartHost();
            stateB.StartHost();

            for (int i = 0; i < 10; i++)
            {
                stateA.AdvanceTime(0.025);
            }

            stateB.AdvanceTime(0.25);

            Assert.That(stateA.TickCount, Is.EqualTo(5));
            Assert.That(stateA.TickCount, Is.EqualTo(stateB.TickCount));
            Assert.That(stateA.ElapsedSeconds, Is.EqualTo(stateB.ElapsedSeconds).Within(1e-9));
        }

        [Test]
        public void AdvanceTime_IgnoresInvalidDeltaValues()
        {
            var state = new BootstrapSessionState(BootstrapSessionConfig.Default());
            state.StartHost();

            Assert.That(state.AdvanceTime(-1.0), Is.EqualTo(0));
            Assert.That(state.AdvanceTime(0.0), Is.EqualTo(0));
            Assert.That(state.AdvanceTime(double.NaN), Is.EqualTo(0));
            Assert.That(state.AdvanceTime(double.PositiveInfinity), Is.EqualTo(0));
            Assert.That(state.TickCount, Is.EqualTo(0));
        }

        [Test]
        public void PauseAndResume_HaltsAndRestoresSimulation()
        {
            var state = new BootstrapSessionState(BootstrapSessionConfig.Default());
            state.StartHost();
            state.AdvanceStep();

            Assert.That(state.SetPaused(true), Is.True);
            Assert.That(state.Phase, Is.EqualTo(BootstrapSessionPhase.Paused));
            Assert.That(state.AdvanceTime(1.0), Is.EqualTo(0));
            Assert.That(state.TickCount, Is.EqualTo(1));

            Assert.That(state.SetPaused(false), Is.True);
            Assert.That(state.Phase, Is.EqualTo(BootstrapSessionPhase.Running));
            Assert.That(state.AdvanceStep(), Is.True);
            Assert.That(state.TickCount, Is.EqualTo(2));
        }

        [Test]
        public void PlayerCount_RespectsHostSlotAndMaxPlayers()
        {
            var config = new BootstrapSessionConfig("S2", "Greybox", 20, 4, true);
            var state = new BootstrapSessionState(config);

            Assert.That(state.TryAddPlayer(), Is.False);
            state.StartHost();
            Assert.That(state.ConnectedPlayers, Is.EqualTo(1));
            Assert.That(state.TryRemovePlayer(), Is.False);

            Assert.That(state.TryAddPlayer(), Is.True);
            Assert.That(state.TryAddPlayer(), Is.True);
            Assert.That(state.TryAddPlayer(), Is.True);
            Assert.That(state.ConnectedPlayers, Is.EqualTo(4));
            Assert.That(state.TryAddPlayer(), Is.False);

            Assert.That(state.TryRemovePlayer(), Is.True);
            Assert.That(state.ConnectedPlayers, Is.EqualTo(3));
        }

        [Test]
        public void StopAndRestart_ResetsTicksAndProducesConsistentSnapshot()
        {
            var state = new BootstrapSessionState(BootstrapSessionConfig.Default());
            state.StartHost();
            state.AdvanceTime(0.5);
            Assert.That(state.TickCount, Is.EqualTo(10));

            Assert.That(state.StopSession(), Is.True);
            Assert.That(state.Phase, Is.EqualTo(BootstrapSessionPhase.Stopped));
            Assert.That(state.IsHostActive, Is.False);
            Assert.That(state.ConnectedPlayers, Is.EqualTo(0));

            Assert.That(state.StartHost(), Is.True);
            Assert.That(state.TickCount, Is.EqualTo(0));

            var snapshot = state.CreateSnapshot();
            Assert.That(snapshot.SessionId, Is.EqualTo("ZSE-SPRINT0-BOOTSTRAP"));
            Assert.That(snapshot.ZoneName, Is.EqualTo("Map01_Lindenstrasse"));
            Assert.That(snapshot.Phase, Is.EqualTo(BootstrapSessionPhase.Running));
            Assert.That(snapshot.IsHostActive, Is.True);
            Assert.That(snapshot.ConnectedPlayers, Is.EqualTo(1));
            Assert.That(snapshot.MaxPlayers, Is.EqualTo(4));
        }
    }
}
