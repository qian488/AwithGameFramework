using System;
using Test.Application.Combat;
using Test.Domain.Combat;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Users;
using Numerics = System.Numerics;

namespace Test.Client.Combat
{
    internal sealed class RaidDevices : IDisposable
    {
        private readonly RaidSession session;
        private readonly InputDevice[] devices = new InputDevice[2];
        private readonly InputUser[] users = new InputUser[2];
        private Mouse mouse;

        internal RaidDevices(RaidSession session) => this.session = session;
        internal InputDevice PlayerOne => devices[0];
        internal Mouse PlayerOneMouse => devices[0] is Keyboard && mouse?.added == true ? mouse : null;
        internal string Label(int seat) => devices[seat] is Keyboard ? "Keyboard + mouse" :
            devices[seat] is Gamepad gamepad ? gamepad.displayName : "No device";

        internal bool Poll(bool startWhenReady = true)
        {
            for (int seat = 0; seat < devices.Length; seat++)
            {
                var device = devices[seat];
                if (device == null || device.added) continue;
                session.LoseDevice(device.deviceId);
                Unpair(seat);
            }
            if (session.Phase != RaidPhase.Lobby && session.Phase != RaidPhase.WaitingForDevices &&
                session.Phase != RaidPhase.Result) return false;

            bool claimedFirst = false;
            foreach (var device in InputSystem.devices)
            {
                if (!Confirm(device)) continue;
                int seat = Array.IndexOf(devices, device);
                if (seat >= 0)
                {
                    if (session.Phase == RaidPhase.Lobby) session.ToggleReady(seat, startWhenReady);
                    continue;
                }
                if (device is Keyboard && Array.Exists(devices, candidate => candidate is Keyboard)) continue;
                seat = session.Claim(device.deviceId);
                if (seat < 0) continue;
                devices[seat] = device;
                users[seat] = InputUser.PerformPairingWithDevice(device);
                if (device is Keyboard && Mouse.current != null)
                {
                    mouse = Mouse.current;
                    users[seat] = InputUser.PerformPairingWithDevice(mouse, users[seat]);
                }
                claimedFirst |= seat == 0;
            }

            if (session.Phase == RaidPhase.Lobby)
            {
                for (int seat = 0; seat < devices.Length; seat++)
                {
                    if (!ChangeReadyOrRelease(devices[seat])) continue;
                    if (session.Ready(seat)) session.ToggleReady(seat);
                    else if (session.Release(seat)) Unpair(seat);
                }
            }
            return claimedFirst;
        }

        internal RaidInput Read(int seat)
        {
            if (devices[seat] is Gamepad pad)
            {
                var stick = pad.leftStick.ReadValue();
                return new RaidInput(new Numerics.Vector2(stick.x, stick.y), pad.rightShoulder.isPressed,
                    pad.leftShoulder.isPressed, pad.buttonWest.isPressed, pad.buttonNorth.isPressed);
            }
            if (devices[seat] is Keyboard key)
            {
                var pointer = mouse?.added == true ? mouse : null;
                var move = new Numerics.Vector2(Axis(key.dKey.isPressed, key.aKey.isPressed), Axis(key.wKey.isPressed, key.sKey.isPressed));
                return new RaidInput(move, key.jKey.isPressed || pointer?.leftButton.isPressed == true,
                    key.kKey.isPressed || pointer?.rightButton.isPressed == true, key.spaceKey.isPressed, key.rKey.isPressed);
            }
            return default;
        }

        internal static bool Neutral(RaidInput sample) => Math.Abs(sample.Move.X) <= .15f && Math.Abs(sample.Move.Y) <= .15f &&
            !sample.Attack && !sample.Guard && !sample.Rescue && !sample.Dodge;

        internal static bool Confirm(InputDevice device) => device switch
        {
            Gamepad pad => pad.buttonSouth.wasPressedThisFrame,
            Keyboard keyboard => keyboard.enterKey.wasPressedThisFrame,
            _ => false
        };

        internal static bool Pause(InputDevice device) => device switch
        {
            Gamepad pad => pad.startButton.wasPressedThisFrame,
            Keyboard keyboard => keyboard.escapeKey.wasPressedThisFrame,
            _ => false
        };

        internal static bool ChangeOption(InputDevice device) => device switch
        {
            Gamepad pad => pad.buttonNorth.wasPressedThisFrame,
            Keyboard key => key.gKey.wasPressedThisFrame,
            _ => false
        };

        internal static int MenuMove(InputDevice device) => device switch
        {
            Gamepad pad when pad.dpad.up.wasPressedThisFrame => -1,
            Gamepad pad when pad.dpad.down.wasPressedThisFrame => 1,
            Keyboard key when key.upArrowKey.wasPressedThisFrame => -1,
            Keyboard key when key.downArrowKey.wasPressedThisFrame || key.tabKey.wasPressedThisFrame => 1,
            _ => 0
        };

        private static bool ChangeReadyOrRelease(InputDevice device) => device switch
        {
            Gamepad pad => pad.buttonEast.wasPressedThisFrame,
            Keyboard key => key.backspaceKey.wasPressedThisFrame,
            _ => false
        };

        private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

        private void Unpair(int seat)
        {
            if (devices[seat] is Keyboard) mouse = null;
            if (users[seat].valid) users[seat].UnpairDevicesAndRemoveUser();
            users[seat] = default;
            devices[seat] = null;
        }

        public void Dispose()
        {
            Unpair(0);
            Unpair(1);
        }
    }
}
