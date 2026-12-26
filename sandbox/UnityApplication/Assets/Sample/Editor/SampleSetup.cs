using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

public static class SampleSetup
{
    private const string ScenePath = "Assets/Sample/Sample.unity";

    // Unity -batchmode -quit -executeMethod SampleSetup.Create
    public static void Create()
    {
        var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
        settings.FindProperty("activeInputHandler").intValue = 1;
        settings.FindProperty("m_ActiveColorSpace").intValue = (int)ColorSpace.Linear;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
        AssetDatabase.CreateAsset(rendererData, "Assets/Sample/Renderer.asset");
        var pipeline = UniversalRenderPipelineAsset.Create(rendererData);
        AssetDatabase.CreateAsset(pipeline, "Assets/Sample/Pipeline.asset");
        GraphicsSettings.defaultRenderPipeline = pipeline;
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        AssetDatabase.CreateAsset(material, "Assets/Sample/Cube.mat");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        Camera.main.clearFlags = CameraClearFlags.SolidColor;
        Camera.main.transform.position = new Vector3(0, 0, -8);
        var canvas = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var patch = Child<Image>(canvas, "Latency patch", new Vector2(0, 1), new Vector2(64, 64), Vector2.zero);
        patch.raycastTarget = false;
        var swatch = Child<Image>(canvas, "Color check", new Vector2(1, 1), new Vector2(64, 64), Vector2.zero);
        swatch.color = new Color32(255, 100, 40, 255);
        swatch.raycastTarget = false;
        var label = Child<Text>(canvas, "Label", new Vector2(0.5f, 1), new Vector2(1500, 60), new Vector2(0, -20));
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 36;
        label.alignment = TextAnchor.MiddleCenter;
        label.raycastTarget = false;
        var button = Child<Image>(canvas, "Button", new Vector2(0.5f, 0), new Vector2(360, 110), new Vector2(0, 60));
        button.color = new Color(0.2f, 0.5f, 1);
        var caption = Child<Text>(button.gameObject, "Caption", new Vector2(0.5f, 0.5f), new Vector2(360, 110), Vector2.zero);
        caption.font = label.font;
        caption.fontSize = 40;
        caption.alignment = TextAnchor.MiddleCenter;
        caption.text = "uGUI button";
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        var game = new GameObject("Game").AddComponent<SampleGame>();
        game.Setup(patch, label, material);
        UnityEventTools.AddPersistentListener(button.gameObject.AddComponent<Button>().onClick, game.OnButton);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("SAMPLE READY");
    }

    private static T Child<T>(GameObject parent, string name, Vector2 anchor, Vector2 size, Vector2 offset)
        where T : Graphic
    {
        var graphic = new GameObject(name).AddComponent<T>();
        var rect = graphic.rectTransform;
        rect.SetParent(parent.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.sizeDelta = size;
        rect.anchoredPosition = offset;
        return graphic;
    }
}
