namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitNativeBindingTests
    {
        private const string LastDeviceCases = """
            using System;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using UnityEngine.InputSystem;
            using UnityEngine.InputSystem.Controls;
            using UnityEngine.InputSystem.LowLevel;

            public static class LastDeviceCases
            {
                public static void Run()
                {
                    var keyboard = new Keyboard(101);
                    var mouse = new Mouse(102);
                    var pad = new Gamepad(103);
                    TopiaForgeInputOwnership.ResetViewerForTest();
                    Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Other, "device starts as Other");
                    TopiaForgeDismissStack.Claims = TopiaForgeInputClaim.None;
                    Send(keyboard, keyboard.digit1, 1);
                    Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Keyboard, "unclaimed key press selects Keyboard");
                    Send(pad, pad.buttonWest, 1);
                    Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Gamepad, "unclaimed pad button selects Gamepad");
                    Send(keyboard, keyboard.digit1, 1);
                    Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Gamepad, "held key cannot retake device");
                    Send(mouse, mouse.delta.x, 100);
                    Send(mouse, mouse.scroll.y, 1);
                    Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Gamepad, "pointer movement and scroll never change device");
                    Check(TopiaForgeInputOwnership.LastViewerDevice == UiInputDevice.KeyboardMouse, "existing viewer policy still follows pointer motion");
                    Send(mouse, mouse.rightButton, 1);
                    Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Other, "mouse press selects Other");
                    Send(pad, pad.buttonWest, 1);
                    Send(pad, pad.buttonWest, 0);
                    Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Other, "held pad and release never retake device");
                    Send(pad, pad.buttonWest, 1);
                    Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Gamepad, "new press retakes device");

                    foreach (var stick in new Vector2Control[] { pad.leftStick, pad.rightStick, pad.dpad })
                    {
                        TopiaForgeInputOwnership.ResetViewerForTest();
                        Send(keyboard, keyboard.gallery, 1);
                        Send(pad, stick.x, .49f);
                        Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Keyboard, "below 0.5 does not change device");
                        Send(pad, stick.x, .5f);
                        Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Keyboard, "exactly 0.5 does not change device");
                        Send(pad, stick.x, .5001f);
                        Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Gamepad, "past 0.5 selects Gamepad for each stick and d-pad");
                        Send(mouse, mouse.leftButton, 1);
                        Send(pad, stick.x, .5001f);
                        Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Other, "unchanged held direction cannot retake device");
                        Send(pad, stick.x, 0);
                        Send(pad, stick.y, -.6f);
                        Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Gamepad, "negative delta axis past threshold selects Gamepad");
                        Send(mouse, mouse.leftButton, 0);
                        Send(mouse, mouse.leftButton, 1);
                        Send(pad, stick.y, float.NaN);
                        Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Other, "invalid axis is ignored");
                    }

                    TopiaForgeInputOwnership.ResetViewerForTest();
                    foreach (var button in new[] { pad.buttonSouth, pad.buttonEast, pad.buttonWest, pad.buttonNorth,
                        pad.leftShoulder, pad.rightShoulder, pad.selectButton, pad.startButton, pad.leftStickButton,
                        pad.rightStickButton, pad.leftTrigger, pad.rightTrigger })
                    {
                        Send(mouse, mouse.backButton, 0);
                        Send(mouse, mouse.backButton, 1);
                        Send(pad, button, 1);
                        Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Gamepad, "every gamepad button reports its press");
                    }
                    TopiaForgeDismissStack.Claims = TopiaForgeInputClaim.Back | TopiaForgeInputClaim.Keyboard;
                    TopiaForgeInputOwnership.ResetViewerForTest();
                    var field = new TopiaForgeInputBindingField(UiInputDevice.Gamepad);
                    TopiaForgeBindingCaptureInput.Begin(field);
                    var captured = Send(pad, pad.buttonNorth, 1);
                    Check(captured == 0 && TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Gamepad,
                        "device is observed before key capture masks the packet");
                    Send(keyboard, keyboard.enter, 1);
                    Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Keyboard,
                        "claimed keyboard input also updates device before filtering");
                    TopiaForgeBindingCaptureInput.Reset();
                    TopiaForgeInputOwnership.ResetViewerForTest();
                    Check(TopiaForgeInputOwnership.LastUsedDevice == TopiaForgeInputDevice.Other, "reset returns to Other");
                }

                private static float Send(InputDevice device, InputControl control, float value)
                {
                    var input = new InputEventPtr(typeof(DeltaStateEvent), (control, value));
                    TopiaForgeInputOwnership.Deliver(input, device);
                    return input.Value(control);
                }

                private static void Check(bool pass, string message)
                {
                    if (!pass) throw new InvalidOperationException(message);
                }
            }
            """;
    }
}
