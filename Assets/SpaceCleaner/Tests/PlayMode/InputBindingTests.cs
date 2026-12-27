using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// Checks the real keyboard/mouse bindings from docs/GDD.md with virtual devices
    /// (Input System test fixture), so no physical keyboard is needed.
    /// </summary>
    public class InputBindingTests : InputTestFixture
    {
        private Keyboard _keyboard;
        private Mouse _mouse;
        private InputSystemPlayerInput _reader;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _reader = new InputSystemPlayerInput();
        }

        public override void TearDown()
        {
            _reader.Dispose();
            base.TearDown();
        }

        [Test]
        public void WASD_MapsToMoveAxes()
        {
            Press(_keyboard.wKey);
            Assert.That(_reader.ReadFrame().Move, Is.EqualTo(new Vector2(0f, 1f)));
            Release(_keyboard.wKey);
            Press(_keyboard.sKey);
            Assert.That(_reader.ReadFrame().Move, Is.EqualTo(new Vector2(0f, -1f)));
            Release(_keyboard.sKey);
            Press(_keyboard.aKey);
            Assert.That(_reader.ReadFrame().Move, Is.EqualTo(new Vector2(-1f, 0f)));
            Release(_keyboard.aKey);
            Press(_keyboard.dKey);
            Assert.That(_reader.ReadFrame().Move, Is.EqualTo(new Vector2(1f, 0f)));
        }

        [Test]
        public void SpaceAndCtrl_MapToVertical_ShiftToBoost()
        {
            Press(_keyboard.spaceKey);
            var frame = _reader.ReadFrame();
            Assert.That(frame.Vertical, Is.EqualTo(1f));
            Assert.That(frame.JumpPressed, Is.True, "Space also jumps when walking on the ship.");
            Release(_keyboard.spaceKey);
            Press(_keyboard.leftCtrlKey);
            Assert.That(_reader.ReadFrame().Vertical, Is.EqualTo(-1f));
            Press(_keyboard.leftShiftKey);
            Assert.That(_reader.ReadFrame().Boost, Is.True);
        }

        [Test]
        public void ActionKeys_ArePressedOncePerPress()
        {
            Press(_keyboard.eKey);
            Assert.That(_reader.ReadFrame().InteractPressed, Is.True);
            Release(_keyboard.eKey);
            Press(_keyboard.fKey);
            Assert.That(_reader.ReadFrame().FlashlightPressed, Is.True);
            Release(_keyboard.fKey);
            Press(_keyboard.tabKey);
            Assert.That(_reader.ReadFrame().InventoryPressed, Is.True);
            Release(_keyboard.tabKey);
            Press(_keyboard.escapeKey);
            Assert.That(_reader.ReadFrame().PausePressed, Is.True);
            Release(_keyboard.escapeKey);
            Press(_keyboard.digit3Key);
            Assert.That(_reader.ReadFrame().ToolSlotPressed, Is.EqualTo(3));
            Release(_keyboard.digit3Key);
            Press(_mouse.leftButton);
            var down = _reader.ReadFrame();
            Assert.That(down.PrimaryPressed, Is.True);
            Assert.That(down.PrimaryHeld, Is.True, "Magnet and cutter work while the button is held.");
        }

        [Test]
        public void Tab_IsReportedSeparately_WhileAScreenIsOpen()
        {
            _reader.SetGameplayEnabled(false);
            Press(_keyboard.tabKey);
            var frame = _reader.ReadFrame();
            Assert.That(frame.InventoryPressedInMenu, Is.True, "Tab closes the PDA it has opened");
            Assert.That(frame.InventoryPressed, Is.False, "it opens nothing over another screen");
            Release(_keyboard.tabKey);
            Press(_keyboard.eKey);
            Assert.That(_reader.ReadFrame().InteractPressed, Is.False);
            Release(_keyboard.eKey);
            _reader.SetGameplayEnabled(true);
            Press(_keyboard.tabKey);
            frame = _reader.ReadFrame();
            Assert.That(frame.InventoryPressed, Is.True);
            Assert.That(frame.InventoryPressedInMenu, Is.False);
        }

        [Test]
        public void HoldingAnActionKey_FiresOnlyOnce()
        {
            // M11: the test above only saw the first frame; a key that fired every frame while held would pass it.
            Press(_keyboard.eKey);
            Assert.That(_reader.ReadFrame().InteractPressed, Is.True);
            InputSystem.Update(); // next frame, E still held
            Assert.That(_reader.ReadFrame().InteractPressed, Is.False);
            Release(_keyboard.eKey);

            Press(_keyboard.jKey);
            Assert.That(_reader.ReadFrame().JournalPressed, Is.True, "J opens the journal.");
            InputSystem.Update();
            Assert.That(_reader.ReadFrame().JournalPressed, Is.False);
            Release(_keyboard.jKey);

            Press(_keyboard.f1Key);
            Assert.That(_reader.ReadFrame().DebugPressed, Is.True, "F1 opens the test panel.");
            InputSystem.Update();
            Assert.That(_reader.ReadFrame().DebugPressed, Is.False);
            Release(_keyboard.f1Key);

            Press(_keyboard.escapeKey);
            Assert.That(_reader.ReadFrame().PausePressed, Is.True);
            InputSystem.Update();
            Assert.That(_reader.ReadFrame().PausePressed, Is.False);
            Release(_keyboard.escapeKey);
        }

        [Test]
        public void HeldLeftButton_StaysHeld_UntilReleased()
        {
            Press(_mouse.leftButton);
            _reader.ReadFrame();
            InputSystem.Update();
            Assert.That(_reader.ReadFrame().PrimaryHeld, Is.True);
            Release(_mouse.leftButton);
            Assert.That(_reader.ReadFrame().PrimaryHeld, Is.False);
        }

        [Test]
        public void GameplayDisabled_IgnoresMovement_ButPauseStillWorks()
        {
            _reader.SetGameplayEnabled(false);
            Press(_keyboard.wKey);
            Assert.That(_reader.ReadFrame().Move, Is.EqualTo(Vector2.zero));
            Press(_keyboard.escapeKey);
            Assert.That(_reader.ReadFrame().PausePressed, Is.True);
        }
    }
}
