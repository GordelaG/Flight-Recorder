using FlightRecorder.Client.Logics;
using FlightRecorder.Client.SimConnectMSFS;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using static FlightRecorder.Client.StateMachine;

namespace FlightRecorder.Client.ViewModels.Tests
{
    /// <summary>The panel commands against the real replay engine, ticked like the simulator does.</summary>
    [TestClass]
    public class PanelReplayEngineTests
    {
        [TestMethod]
        public async Task SeekingSkippingAndSpeedKeepTheReplayGoingFromTheNewPosition()
        {
            var connector = new Mock<IConnector>();
            using var replay = new ReplayLogic(NullLogger<ReplayLogic>.Instance, connector.Object);
            var viewModel = new MainViewModel(NullLogger<MainViewModel>.Instance, Mock.Of<IThreadLogic>(), Mock.Of<IRecorderLogic>(), replay, connector.Object);
            replay.CurrentFrameChanged += (_, e) => viewModel.CurrentFrame = e.CurrentFrame;

            var state = State.IdleSaved;
            var stateMachine = new Mock<IStateMachine>();
            stateMachine.Setup(o => o.CurrentState).Returns(() => state);
            stateMachine.Setup(o => o.TransitAsync(It.IsAny<Event>(), It.IsAny<bool>())).Returns((Event e, bool _) =>
            {
                var done = e switch
                {
                    Event.Replay => replay.Replay(),
                    Event.Pause => replay.PauseReplay(),
                    Event.Resume => replay.ResumeReplay(),
                    _ => false,
                };
                if (done) state = e == Event.Pause ? State.PausingSaved : State.ReplayingSaved;
                return Task.FromResult(done);
            });
            var transport = new PanelTransport(stateMachine.Object, replay, viewModel);

            // One frame every 100 ms for 100 s.
            var records = Enumerable.Range(0, 1001).Select(i => new SavedData.SavedRecord(i * 100, new AircraftPosition())).ToList();
            replay.FromData("test.fltrec", new SavedData("test", 0, 100000, (SimState?)null, records));

            void Run(int milliseconds)
            {
                Thread.Sleep(milliseconds);
                connector.Raise(o => o.Frame += null, EventArgs.Empty);
            }

            Assert.IsTrue(await transport.PlayAsync());
            Run(500);
            AssertFrame(5);

            await transport.SeekAsync(0.5);
            Run(500);
            AssertFrame(505);

            await transport.SkipAsync(-10);
            Run(500);
            AssertFrame(410);

            await transport.PauseAsync();
            await transport.SkipAsync(-20);
            replay.ChangeRate(4);
            await transport.PlayAsync();
            Run(500);
            AssertFrame(230);

            void AssertFrame(int expected) =>
                Assert.IsTrue(Math.Abs(viewModel.CurrentFrame - expected) <= 4, $"Frame {viewModel.CurrentFrame}, expected about {expected}.");
        }
    }
}
