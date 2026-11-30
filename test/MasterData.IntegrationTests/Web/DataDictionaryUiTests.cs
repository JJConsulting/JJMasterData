using System.Text.RegularExpressions;
using JJMasterData.Core.DataDictionary.Models.Actions;

namespace JJMasterData.IntegrationTests.Web;

[Collection(IntegrationTestCollection.Name)]
public sealed class DataDictionaryUiTests(IntegrationTestFixture fixture) : MasterDataWebPageTest(fixture)
{
    [Fact]
    public async Task Should_Create_Data_Dictionary_From_Playwright()
    {
        var elementName = $"Playwright{Guid.NewGuid():N}";

        await Page.GotoAsync("/DataDictionary/Element/Add");
        await Page.Locator("#Name").FillAsync(elementName);
        await Page.Locator("form button[type='submit']").ClickAsync();

        await Page.WaitForURLAsync(new Regex($".*/DataDictionary/Entity/Index/{Regex.Escape(elementName)}$", RegexOptions.IgnoreCase));
        await Page.Locator("#Entity_Name").WaitForAsync();

        Assert.Contains($"/DataDictionary/Entity/Index/{elementName}", new Uri(Page.Url).AbsolutePath, StringComparison.OrdinalIgnoreCase);
        await Expect(Page.Locator("#Entity_Name")).ToHaveValueAsync(elementName);
    }

    [Theory]
    [InlineData(ImportAction.ActionName, "divImportAction", "HelpText")]
    [InlineData(ExportAction.ActionName, "divExportAction", "FileName")]
    public async Task ProcessOptions_Should_Lay_Out_Both_Sql_Editors_Above_The_Settings(
        string actionName, string tabId, string actionSettingId)
    {
        var elementName = $"Playwright{Guid.NewGuid():N}";
        await Fixture.CreateDataDictionaryAsync(elementName);
        await Page.SetViewportSizeAsync(1440, 900);

        await Page.GotoAsync($"/DataDictionary/Actions/Index/{elementName}?source=GridToolbar&actionName={actionName}");
        await Page.Locator($"a[href='#{tabId}']").ClickAsync();

        var tab = Page.Locator($"#{tabId}");
        var beforeEditor = tab.Locator("#ProcessOptions_CommandBeforeProcess-editor");
        var afterEditor = tab.Locator("#ProcessOptions_CommandAfterProcess-editor");
        var scope = tab.Locator("#ProcessOptions_Scope");
        var actionSetting = tab.Locator($"#{actionSettingId}");

        await Expect(actionSetting).ToBeVisibleAsync();
        var beforeBounds = await beforeEditor.BoundingBoxAsync();
        var afterBounds = await afterEditor.BoundingBoxAsync();
        var scopeBounds = await scope.BoundingBoxAsync();
        var settingBounds = await actionSetting.BoundingBoxAsync();

        Assert.NotNull(beforeBounds);
        Assert.NotNull(afterBounds);
        Assert.NotNull(scopeBounds);
        Assert.NotNull(settingBounds);
        Assert.True(beforeBounds.Y + beforeBounds.Height <= afterBounds.Y);
        Assert.True(afterBounds.Y + afterBounds.Height <= scopeBounds.Y);
        Assert.True(scopeBounds.Y + scopeBounds.Height <= settingBounds.Y);
    }
}
