// Unity would ask about the prefab in a dialog when it quits.
var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();

if (stage != null)
{
    stage.ClearDirtiness();
}

return true;
