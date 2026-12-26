if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode || UnityEditor.EditorApplication.isCompiling || UnityEditor.EditorApplication.isUpdating)
{
    return null;
}

var unsaved = new System.Collections.Generic.List<string>();

for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
{
    var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);

    if (scene.isDirty)
    {
        unsaved.Add(scene.path.Length > 0 ? scene.path : "A new scene");
    }
}

var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();

if (stage != null && stage.scene.isDirty)
{
    unsaved.Add(stage.assetPath);
}

return string.Join("\n", unsaved);
