using Avalonia.Controls;
using Avalonia.Media;

namespace GroveGames.Canopy.Desktop.Tests;

public sealed class CanopyApplicationTests
{
    [Theory]
    [InlineData(FontWeight.Normal)]
    [InlineData(FontWeight.Medium)]
    [InlineData(FontWeight.SemiBold)]
    [InlineData(FontWeight.Bold)]
    public Task Text_InAWindow_IsRubikInItsOwnWeight(FontWeight weight)
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = new Window();
            window.Show();

            var isFound = FontManager.Current.TryGetGlyphTypeface(new Typeface(window.FontFamily, weight: weight), out var typeface);

            Assert.True(isFound);
            Assert.StartsWith("Rubik", typeface!.FamilyName);
            Assert.Equal(weight, typeface.Weight);
            Assert.Equal(FontSimulations.None, typeface.FontSimulations);
            window.Close();
            return Task.CompletedTask;
        });
    }
}
