using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using Sap.DriverServer.Domain.UnitTests.Support;
using Sap.DriverServer.Models;

namespace Sap.DriverServer.Domain.UnitTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("UnitTest")]
[TestCategory("Xpath3")]
public class Xpath3EngineTests
{
    // Identifies the container of every control in the test screen.
    private const string UserAreaId = "/app/con[0]/ses[0]/wnd[0]/usr";

    [TestMethod(DisplayName = "Verify that both engines return the same matches in the same order for a session search.")]
    #region *** Data Set ***
    [DataRow(LocationStrategyModel.Xpath, "//GuiButton")]
    [DataRow(LocationStrategyModel.Xpath, "//*")]
    [DataRow(LocationStrategyModel.Xpath, "/GuiSession/GuiMainWindow/GuiUserArea/GuiButton[2]")]
    [DataRow(LocationStrategyModel.Xpath, "/GuiSession//GuiTextField[@name='txtUSER']")]
    [DataRow(
        LocationStrategyModel.Xpath,
        "//GuiButton[@id='/app/con[0]/ses[0]/wnd[0]/usr/btnSAVE']"
    )]
    [DataRow(LocationStrategyModel.Xpath, "//GuiButton[contains(@text, 'av')]")]
    [DataRow(LocationStrategyModel.Xpath, "//GuiButton[last()]")]
    [DataRow(LocationStrategyModel.Xpath, "//*[@changeable='true' and @text]")]
    [DataRow(LocationStrategyModel.Xpath, "//GuiTextField/following-sibling::GuiButton")]
    [DataRow(LocationStrategyModel.Xpath, "//GuiPasswordField[@text]")]
    [DataRow(LocationStrategyModel.Xpath, "//GuiLabel")]
    [DataRow(LocationStrategyModel.TagName, "GuiButton")]
    [DataRow(LocationStrategyModel.TagName, "not a name")]
    [DataRow(LocationStrategyModel.CssSelector, "GuiButton[text='Save']")]
    [DataRow(LocationStrategyModel.CssSelector, "[name='txtUSER']")]
    [DataRow(LocationStrategyModel.CssSelector, "#wnd[0]/usr/btnSAVE")]
    [DataRow(LocationStrategyModel.CssSelector, "GuiButton[id='wnd[0]/usr/btnSAVE']")]
    [DataRow(LocationStrategyModel.SapId, "wnd[0]/usr/btnSAVE")]
    #endregion
    public void NewSearchSameMatchesTest(string strategy, string value)
    {
        // Arrange: one screen and one locator for both engines.
        var application = NewScreen();
        var locator = new LocationStrategyModel
        {
            Using = strategy,
            Value = value
        };

        // Act: search the session with each engine.
        var legacy = FindIds(
            application,
            contextId: "/app/con[0]/ses[0]",
            locator,
            XpathEngines.Legacy
        );
        var xpath3 = FindIds(
            application,
            contextId: "/app/con[0]/ses[0]",
            locator,
            XpathEngines.Xpath3
        );

        // Assert: the identifiers and their order are equal.
        Assert.AreSequenceEqual(legacy, xpath3);
    }

    [TestMethod(DisplayName = "Verify that Xpath3 finds the elements that XPath 3.1 functions and relative steps select.")]
    #region *** Data Set ***
    [DataRow("/app/con[0]/ses[0]", "//GuiButton[matches(@text, '^s.*e$', 'i')]", "btnSAVE")]
    [DataRow("/app/con[0]/ses[0]", "//GuiButton[lower-case(@text) = ('back', 'exit')]", "btnBACK")]
    [DataRow(UserAreaId, "./GuiButton[1]", "btnSAVE")]
    [DataRow(UserAreaId, "/*//GuiButton[2]", "btnBACK")]
    [DataRow(UserAreaId + "/btnSAVE", ".", "btnSAVE")]
    [DataRow(UserAreaId + "/btnSAVE", "../GuiTextField", "txtUSER")]
    [DataRow(UserAreaId + "/btnSAVE", "./GuiButton", null)]
    #endregion
    public void NewSearchXpath3Test(string contextId, string xpath, string expectedName)
    {
        // Arrange: a search from the session or from one element.
        var application = NewScreen();
        var locator = NewXpathLocator(xpath);

        // Act: search with the new engine.
        var ids = FindIds(application, contextId, locator, XpathEngines.Xpath3);

        // Assert: only the expected control matches, or none when no name is expected.
        string[] expectedIds = expectedName is null
            ? []
            : [$"{UserAreaId}/{expectedName}"];
        Assert.AreSequenceEqual(expectedIds, ids);
    }

    [TestMethod(DisplayName = "Verify that Xpath3 reports a locator it rejects as no such element with the cause.")]
    #region *** Data Set ***
    [DataRow("//GuiButton[")]
    [DataRow("count(//GuiButton)")]
    [DataRow("//GuiButton/@text")]
    [DataRow("//GuiButton[error()]")]
    [DataRow("doc('file:///c:/secret.xml')")]
    [DataRow("Hello, world!")]
    #endregion
    public void NewSearchInvalidLocatorTest(string xpath)
    {
        // Arrange: a locator that is not valid or does not select elements.
        var application = NewScreen();
        var locator = NewXpathLocator(xpath);

        // Act: search with the new engine.
        var exception = Assert.ThrowsExactly<SapDriverException>(() =>
            FindIds(application, contextId: "/app/con[0]/ses[0]", locator, XpathEngines.Xpath3));

        // Assert: the answer is a miss that names the locator and the cause.
        Assert.AreEqual(WebDriverErrorCodes.NoSuchElement, exception.Error);
        Assert.AreEqual((int)HttpStatusCode.NotFound, exception.StatusCode);
        Assert.Contains(xpath, exception.Message);
        Assert.Contains(". Reason: ", exception.Message);
    }

    [TestMethod(DisplayName = "Verify that Legacy still reports an invalid locator as invalid selector.")]
    public void NewSearchLegacyInvalidLocatorTest()
    {
        // Arrange: a locator with a missing bracket.
        var application = NewScreen();
        var locator = NewXpathLocator("//GuiButton[");

        // Act: search with the original engine.
        var exception = Assert.ThrowsExactly<SapDriverException>(() =>
            FindIds(application, contextId: "/app/con[0]/ses[0]", locator, XpathEngines.Legacy));

        // Assert: the published error did not change.
        Assert.AreEqual(WebDriverErrorCodes.InvalidSelector, exception.Error);
        Assert.AreEqual((int)HttpStatusCode.BadRequest, exception.StatusCode);
    }

    [TestMethod(DisplayName = "Verify that the second stage of an Xpath3 search works on the copied tree and never reads SAP GUI.")]
    public void NewSearchSecondStageTest()
    {
        // Arrange: start a search that needs the engine, then change the live control.
        var application = NewScreen();
        var button = (FakeSapGuiNode)application.FindById($"{UserAreaId}/btnSAVE");
        var search = ElementLocator.NewSearch(new ElementSearchModel
        {
            Application = application,
            Context = application.FindById("/app/con[0]/ses[0]"),
            Engine = XpathEngines.Xpath3,
            Locator = NewXpathLocator("//GuiButton[upper-case(@text) = 'SAVE']")
        });
        button.With("Text", "Changed");

        // Act: finish the search after the change.
        var matches = search();

        // Assert: the result shows the tree as it was read in the first stage.
        Assert.AreEqual(button.Id, matches.Single().SapId);
    }

    [TestMethod(DisplayName = "Verify that the argument, the setting and the default select the engine of the server in this order.")]
    #region *** Data Set ***
    [DataRow(null, null, XpathEngines.Legacy)]
    [DataRow(null, "xpath3", XpathEngines.Xpath3)]
    [DataRow("XPATH3", null, XpathEngines.Xpath3)]
    [DataRow("Legacy", "Xpath3", XpathEngines.Legacy)]
    #endregion
    public void ServerEngineTest(string argument, string setting, string expectedEngine)
    {
        // Arrange: a server with the given argument and setting.
        using var factory = NewFactory(
            NewScreen(),
            argument,
            setting
        );

        // Act: start the server and read its settings.
        var settings = factory.Services.GetRequiredService<SapDriverSettings>();

        // Assert: the first source with a value wins, in any letter case.
        Assert.AreEqual(expectedEngine, settings.XpathEngine);
    }

    [TestMethod(DisplayName = "Verify that the server does not start with an unknown engine name.")]
    #region *** Data Set ***
    [DataRow("Xpath4", null)]
    [DataRow(null, "Xpath4")]
    #endregion
    public void ServerUnknownEngineTest(string argument, string setting)
    {
        // Arrange: a server with a misspelled engine.
        using var factory = NewFactory(
            NewScreen(),
            argument,
            setting
        );

        // Act: start the server.
        var exception = Assert.Throws<ArgumentException>(() => factory.Services);

        // Assert: the message lists the supported names.
        Assert.Contains("Use 'Legacy' or 'Xpath3'", exception.Message);
    }

    [TestMethod(DisplayName = "Verify that the session option overrides the engine of the server over HTTP.")]
    #region *** Data Set ***
    [DataRow("Legacy", "Xpath3", HttpStatusCode.NotFound)]
    [DataRow("Legacy", "xpath3", HttpStatusCode.NotFound)]
    [DataRow("Legacy", "", HttpStatusCode.BadRequest)]
    [DataRow("Xpath3", "Legacy", HttpStatusCode.BadRequest)]
    [DataRow("Xpath3", null, HttpStatusCode.NotFound)]
    #endregion
    public async Task SessionEngineTestAsync(
        string setting,
        string option,
        HttpStatusCode expectedStatus
    )
    {
        // Arrange: a session whose engine is visible in the answer to an invalid locator.
        using var factory = NewFactory(
            NewScreen(),
            argument: null,
            setting
        );
        using var client = factory.CreateClient();
        var (_, session) = await SendRequestAsync(
            client,
            "/session",
            NewSessionBody(option)
        );

        // The next request addresses the session by its identifier.
        var id = session.GetProperty("value").GetProperty("sessionId").GetString();

        // Act: send the invalid locator.
        var (status, answer) = await SendRequestAsync(
            client,
            path: $"/session/{id}/element",
            body: new
            {
                @using = "xpath",
                value = "//GuiButton["
            }
        );

        // Assert: only Xpath3 answers with a miss and a cause.
        var message = answer.GetProperty("value").GetProperty("message").GetString();
        Assert.AreEqual(expectedStatus, status);
        Assert.AreEqual(expectedStatus == HttpStatusCode.NotFound, message.Contains(". Reason: "));
    }

    [TestMethod(DisplayName = "Verify that a session with an unknown engine is rejected and not created.")]
    public async Task SessionUnknownEngineTestAsync()
    {
        // Arrange: a server with the default settings.
        using var factory = NewFactory(
            NewScreen(),
            argument: null,
            setting: null
        );
        using var client = factory.CreateClient();

        // Act: ask for an engine that does not exist.
        var (status, answer) = await SendRequestAsync(
            client,
            "/session",
            NewSessionBody("Xpath4")
        );

        // Assert: the answer names the problem and no session is stored.
        var error = answer.GetProperty("value").GetProperty("error").GetString();
        Assert.AreEqual(HttpStatusCode.BadRequest, status);
        Assert.AreEqual(WebDriverErrorCodes.InvalidArgument, error);
        Assert.IsEmpty(factory.Services.GetRequiredService<IDictionary<string, SapSessionModel>>());
    }

    // Runs both stages of a search and returns the identifiers in result order.
    // The search starts at the session, or at the element when the identifier names one.
    private static string[] FindIds(
        FakeSapGuiNode application,
        string contextId,
        LocationStrategyModel locator,
        string engine
    )
    {
        var search = ElementLocator.NewSearch(new ElementSearchModel
        {
            Application = application,
            Context = application.FindById(contextId),
            Engine = engine,
            IsElement = contextId.Contains("/wnd["),
            Locator = locator
        });

        // Run the second stage here, because the fake tree has no thread of its own.
        return [.. search().Select(i => i.SapId)];
    }

    // Creates the production server over a fake tree. The argument and the setting arrive as on a command line.
    private static WebApplicationFactory<Program> NewFactory(
        FakeSapGuiNode application,
        string argument,
        string setting
    )
    {
        // Replace only the scripting host, so the settings follow the production path.
        var engine = new FakeSapGuiEngine(application);

        // Configure the server as Program.cs does, with the fake host in place of SAP GUI.
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            // Pass each value only when the test provides it.
            if (argument is not null)
            {
                builder.UseSetting("xpath-engine", argument);
            }

            // The setting has a lower priority than the argument.
            if (setting is not null)
            {
                builder.UseSetting("SapDriver:XpathEngine", setting);
            }

            // Replace the host last, after the production registrations.
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ISapScriptingHost>();
                services.AddSingleton<ISapScriptingHost>(_ => TestHosts.NewHost(engine));
            });
        });
    }

    // Creates a screen with two buttons, a text field and a password field.
    private static FakeSapGuiNode NewScreen()
    {
        var application = FakeSapTree.NewApplication();
        var userArea = (FakeSapGuiNode)application.FindById(UserAreaId);

        // The password text must never reach a result.
        AddControl("txtUSER", "GuiTextField", "tester");
        AddControl("pwdCODE", "GuiPasswordField", "secret");
        AddControl("btnSAVE", "GuiButton", "Save");
        AddControl("btnBACK", "GuiButton", "Back");

        // The search starts at the session or at one of these controls.
        return application;

        // Adds one control with its text to the user area.
        void AddControl(string name, string type, string text)
        {
            FakeSapTree.AddControl(userArea, name, type).With("Text", text);
        }
    }

    // Builds a new session request. A null engine leaves the option out.
    private static object NewSessionBody(string engine)
    {
        var options = new Dictionary<string, object>();

        // Leave the option out to test the server default.
        if (engine is not null)
        {
            options["xpathEngine"] = engine;
        }

        // Place the options where a WebDriver client sends them.
        var alwaysMatch = new Dictionary<string, object>
        {
            [SapCapabilities.Options] = options
        };

        return new { capabilities = new { alwaysMatch } };
    }

    // Creates an XPath locator.
    private static LocationStrategyModel NewXpathLocator(string xpath)
    {
        return new LocationStrategyModel
        {
            Using = LocationStrategyModel.Xpath,
            Value = xpath
        };
    }

    // Sends a JSON body and reads the status with the JSON answer.
    private static async Task<(HttpStatusCode Status, JsonElement Answer)> SendRequestAsync(
        HttpClient client,
        string path,
        object body
    )
    {
        // Serialize the names as written, because the body already uses the wire names.
        var json = JsonSerializer.Serialize(body);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(path, content);
        var answer = await response.Content.ReadAsStringAsync();

        // Return both parts, because an error answer has a body too.
        return (response.StatusCode, JsonDocument.Parse(answer).RootElement);
    }
}
