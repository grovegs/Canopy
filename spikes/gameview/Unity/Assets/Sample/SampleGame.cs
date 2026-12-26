using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Spinning cubes, a uGUI button, and a corner patch that flips on every press (read by the latency probe).</summary>
public sealed class SampleGame : MonoBehaviour
{
    [SerializeField] private Image _patch;
    [SerializeField] private Text _label;
    private int _presses;
    private int _buttonClicks;
    private Transform[] _cubes;

    public void Setup(Image patch, Text label)
    {
        _patch = patch;
        _label = label;
    }

    public void OnButton()
    {
        _buttonClicks++;
    }

    private void Start()
    {
        _cubes = new Transform[600];
        for (var i = 0; i < _cubes.Length; i++)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            cube.position = new Vector3((i % 30 - 15) * 1.4f, (i / 30 - 10) * 1.4f, 12);
            cube.GetComponent<Renderer>().material.color = Color.HSVToRGB(i / 600f, 0.7f, 1);
            _cubes[i] = cube;
        }
    }

    private void Update()
    {
        foreach (var cube in _cubes)
        {
            cube.Rotate(40 * Time.deltaTime, 70 * Time.deltaTime, 0);
        }

        foreach (var device in InputSystem.devices)
        {
            if (device is Mouse mouse && mouse.leftButton.wasPressedThisFrame)
            {
                _presses++;
                Debug.Log($"PRESS at {mouse.position.ReadValue()}");
                Camera.main.backgroundColor = Color.HSVToRGB(_presses * 0.13f % 1, 0.6f, 0.35f);
            }
        }

        _patch.color = (_presses & 1) == 1 ? Color.white : Color.black;
        _label.text = $"Presses {_presses}   Button {_buttonClicks}   {1 / Time.smoothDeltaTime:0} FPS";
    }
}
