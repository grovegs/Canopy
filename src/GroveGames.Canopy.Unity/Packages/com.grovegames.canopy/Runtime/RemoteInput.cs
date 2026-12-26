using System.Collections.Concurrent;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace GroveGames.Canopy.Unity
{
    // Feeds the input from Canopy into a mouse and a keyboard of its own. Everything but Enqueue runs on the main thread.
    internal sealed class RemoteInput
    {
        private const int MaxQueued = 4096;

        private readonly ConcurrentQueue<GameMessage> _messages;
        private Mouse? _mouse;
        private Keyboard? _keyboard;
        private MouseState _mouseState;
        private KeyboardState _keyboardState;
        private Vector2 _size;
        private InputSettings.BackgroundBehavior _backgroundBehavior;
        private InputSettings.EditorInputBehaviorInPlayMode _editorBehavior;

        public RemoteInput()
        {
            _messages = new ConcurrentQueue<GameMessage>();
        }

        public void SetSize(int width, int height)
        {
            _size = new Vector2(width, height);
        }

        // A paused Editor reads nothing. Rather than replay old input later, the queue starts over.
        public void Enqueue(in GameMessage message)
        {
            if (_messages.Count >= MaxQueued)
            {
                _messages.Clear();
                _messages.Enqueue(new GameMessage(GameMessageKind.ResetInput));
            }

            _messages.Enqueue(message);
        }

        public void Start()
        {
            var settings = InputSystem.settings;
            _backgroundBehavior = settings.backgroundBehavior;
            _editorBehavior = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _messages.Clear();
            _mouseState = default;
            _keyboardState = default;
            _mouse = InputSystem.AddDevice<Mouse>("Canopy Mouse");
            _keyboard = InputSystem.AddDevice<Keyboard>("Canopy Keyboard");
            InputSystem.onBeforeUpdate += Pump;
        }

        public void Stop()
        {
            InputSystem.onBeforeUpdate -= Pump;

            if (_mouse != null)
            {
                InputSystem.RemoveDevice(_mouse);
            }

            if (_keyboard != null)
            {
                InputSystem.RemoveDevice(_keyboard);
            }

            var settings = InputSystem.settings;
            settings.backgroundBehavior = _backgroundBehavior;
            settings.editorInputBehaviorInPlayMode = _editorBehavior;
        }

        // Runs before the input update, so the frame that follows already sees a press.
        private void Pump()
        {
            if (_mouse == null || _keyboard == null)
            {
                return;
            }

            while (_messages.TryDequeue(out var message))
            {
                switch (message.Kind)
                {
                    case GameMessageKind.Pointer:
                        QueuePointer(_mouse, message);
                        break;
                    case GameMessageKind.Scroll:
                        _mouseState.delta = Vector2.zero;
                        _mouseState.scroll = new Vector2(message.X, message.Y);
                        InputSystem.QueueStateEvent(_mouse, _mouseState);
                        _mouseState.scroll = Vector2.zero;
                        break;
                    case GameMessageKind.Key:
                        QueueKey(_keyboard, message);
                        break;
                    case GameMessageKind.ResetInput:
                        QueueReset(_mouse, _keyboard);
                        break;
                }
            }
        }

        // Screen.width would be wrong here: during the input update it describes whichever Editor window is current.
        private void QueuePointer(Mouse mouse, in GameMessage message)
        {
            var position = new Vector2(message.X * _size.x, (1 - message.Y) * _size.y);
            _mouseState.delta = position - _mouseState.position;
            _mouseState.position = position;

            if (message.A != 0)
            {
                var button = message.B switch
                {
                    1 => MouseButton.Right,
                    2 => MouseButton.Middle,
                    _ => MouseButton.Left,
                };
                _mouseState = _mouseState.WithButton(button, message.A == 1);
            }

            InputSystem.QueueStateEvent(mouse, _mouseState);
        }

        private void QueueKey(Keyboard keyboard, in GameMessage message)
        {
            var key = KeyUsage.GetKey(message.A);

            if (key == Key.None)
            {
                return;
            }

            _keyboardState.Set(key, message.B == 1);
            InputSystem.QueueStateEvent(keyboard, _keyboardState);
        }

        private void QueueReset(Mouse mouse, Keyboard keyboard)
        {
            _mouseState = new MouseState { position = _mouseState.position };
            _keyboardState = default;
            InputSystem.QueueStateEvent(mouse, _mouseState);
            InputSystem.QueueStateEvent(keyboard, _keyboardState);
        }
    }
}
