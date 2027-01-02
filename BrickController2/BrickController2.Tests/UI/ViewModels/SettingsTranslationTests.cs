// Checks that the translation keys introduced for the collapsible settings page exist in every supported language.
using BrickController2.Resources;
using FluentAssertions;
using System.Globalization;
using Xunit;

namespace BrickController2.Tests.UI.ViewModels;

public class SettingsTranslationTests
{
    [Theory]
    [InlineData("Advanced")]
    [InlineData("ExpandGroup")]
    [InlineData("CollapseGroup")]
    public void NewKeys_AreTranslatedIntoGermanAndHungarian(string key)
    {
        var english = TranslationResources.ResourceManager.GetString(key, CultureInfo.InvariantCulture);
        var german = TranslationResources.ResourceManager.GetString(key, new CultureInfo("de"));
        var hungarian = TranslationResources.ResourceManager.GetString(key, new CultureInfo("hu"));

        english.Should().NotBeNullOrWhiteSpace();
        // a missing translation would silently fall back to the English text
        german.Should().NotBeNullOrWhiteSpace().And.NotBe(english);
        hungarian.Should().NotBeNullOrWhiteSpace().And.NotBe(english);
    }
}
