for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
{
    var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);

    if (scene.isDirty)
    {
        // Without a path Unity would open a file picker that nobody sees.
        var path = scene.path.Length > 0 ? scene.path : UnityEditor.AssetDatabase.GenerateUniqueAssetPath("Assets/Untitled.unity");
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path);
    }
}

var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();

if (stage != null && stage.scene.isDirty)
{
    UnityEditor.PrefabUtility.SaveAsPrefabAsset(stage.prefabContentsRoot, stage.assetPath, out var isSaved);

    if (isSaved)
    {
        stage.ClearDirtiness();
    }
}

UnityEditor.AssetDatabase.SaveAssets();
return true;
