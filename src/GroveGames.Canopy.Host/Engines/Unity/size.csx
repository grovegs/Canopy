// PlayModeWindow keeps one size with this name and changes it, so the user's own list stays as it is.
const string name = "Canopy";
const string before = "canopy.size";
var width = WIDTH;
var height = HEIGHT;
var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
var type = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView");
var views = type == null ? new UnityEngine.Object[0] : UnityEngine.Resources.FindObjectsOfTypeAll(type);
var index = type?.GetProperty("selectedSizeIndex", flags);
var current = views.Length == 0 ? null : type.GetProperty("currentGameViewSize", flags)?.GetValue(views[0]);
var isOurs = current?.GetType().GetProperty("baseText")?.GetValue(current) as string == name;
if (width > 0)
{
    if (current != null && index != null && !isOurs)
    {
        UnityEditor.SessionState.SetInt(before, (int)index.GetValue(views[0]));
    }
    UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)height, name);
}
else if (isOurs && index != null)
{
    index.SetValue(views[0], UnityEditor.SessionState.GetInt(before, 0));
}
return "done";
