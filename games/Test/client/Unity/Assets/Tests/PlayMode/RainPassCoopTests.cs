using System.Collections;
using NUnit.Framework;
using Test.Application.Combat;
using Test.Application.Showcase;
using Test.Client.Showcase;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Users;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Test.Client.Tests
{
    public sealed class RainPassCoopTests
    {
        private Gamepad first, second;

        [UnityTest]
        public IEnumerator SecondSeatKeepsItsControlsOutOfTheSharedPauseMenu()
        {
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            while (!startup.IsCompleted) yield return null;
            var hub = startup.GetAwaiter().GetResult();
            int usersBefore = InputUser.all.Count;
            ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.RainPassCoop]);
            var playing = ShowcasePlayerSmoke.Playing(hub);
            while (!playing.IsCompleted) yield return null;
            playing.GetAwaiter().GetResult();
            var raid = hub.Raid;
            first = InputSystem.AddDevice<Gamepad>();
            second = InputSystem.AddDevice<Gamepad>();
            yield return Press(first, GamepadButton.South);
            yield return Press(second, GamepadButton.South);
            yield return Press(first, GamepadButton.South);
            yield return Press(second, GamepadButton.South);
            Assert.That(raid.Session.Phase, Is.EqualTo(RaidPhase.Fighting));
            Assert.That(raid.Session.Device(0), Is.EqualTo(first.deviceId));
            Assert.That(raid.Session.Device(1), Is.EqualTo(second.deviceId));
            yield return Press(first, GamepadButton.Start);
            Assert.That(raid.Session.Phase, Is.EqualTo(RaidPhase.Paused));
            int tick = raid.Session.State.Tick;
            yield return Press(second, GamepadButton.South);
            Assert.That(raid.Session.Phase, Is.EqualTo(RaidPhase.Paused));
            Assert.That(raid.Session.State.Tick, Is.EqualTo(tick));
            ShowcasePlayerSmoke.Click(raid.View.Leave);
            var returned = ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.RainPassCoop);
            while (!returned.IsCompleted) yield return null;
            returned.GetAwaiter().GetResult();
            Assert.That(InputUser.all.Count, Is.EqualTo(usersBefore));
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (first?.added == true) InputSystem.RemoveDevice(first);
            if (second?.added == true) InputSystem.RemoveDevice(second);
            yield return SceneManager.LoadSceneAsync("SampleScene");
        }

        private static IEnumerator Press(Gamepad device, GamepadButton key)
        {
            InputSystem.QueueStateEvent(device, new GamepadState().WithButton(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(device, new GamepadState());
            yield return null;
            yield return null;
        }
    }
}
