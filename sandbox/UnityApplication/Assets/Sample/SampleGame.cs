using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Spinning cubes, a uGUI button, and a corner patch that flips with every press.
public sealed class SampleGame : MonoBehaviour
{
    [SerializeField] private Image? _patch;
    [SerializeField] private Text? _label;
    [SerializeField] private Material? _material;
    private Transform[]? _cubes;
    private int _presses;
    private int _clicks;
    private int _keys;
    private float _scroll;

    public void Setup(Image patch, Text label, Material material)
    {
        _patch = patch;
        _label = label;
        _material = material;
    }

    public void OnButton()
    {
        _clicks++;
    }

    private void Start()
    {
        _cubes = new Transform[600];

        for (var i = 0; i < _cubes.Length; i++)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.position = new Vector3(((i % 30) - 15) * 1.4f, ((i / 30) - 10) * 1.4f, 12);
            var cubeRenderer = cube.GetComponent<Renderer>();
            cubeRenderer.sharedMaterial = _material;
            cubeRenderer.material.color = Color.HSVToRGB(i / 600f, 0.7f, 1);
            _cubes[i] = cube.transform;
        }
    }

    private void Update()
    {
        foreach (var cube in _cubes!)
        {
            cube.Rotate(40 * Time.deltaTime, 70 * Time.deltaTime, 0);
        }

        foreach (var device in InputSystem.devices)
        {
            if (device is Mouse mouse)
            {
                _presses += mouse.leftButton.wasPressedThisFrame ? 1 : 0;
                _scroll += mouse.scroll.ReadValue().y;
            }
            else if (device is Keyboard keyboard)
            {
                _keys += keyboard.anyKey.wasPressedThisFrame ? 1 : 0;
            }
        }

        _patch!.color = (_presses & 1) == 1 ? Color.white : Color.black;
        _label!.text = $"Presses {_presses}  Button {_clicks}  Keys {_keys}  Scroll {_scroll:0.#}  {1 / Time.smoothDeltaTime:0} FPS";
    }
}
