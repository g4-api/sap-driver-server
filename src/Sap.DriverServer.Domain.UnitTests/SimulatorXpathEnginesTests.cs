using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using Sap.DriverServer.Domain.UnitTests.Support;
using Sap.DriverServer.Inspector.Services;
using Sap.DriverServer.Models;

namespace Sap.DriverServer.Domain.UnitTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("SapSimulator")]
public class SimulatorXpathEnginesTests
{
    // Repeats each lookup, so one slow call does not decide the reported time.
    private const int Repetitions = 15;

    // Lists locators from the cheapest search to the most expensive one.
    private static readonly string[] Locators =
    [
        "//GuiOkCodeField[@id='/app/con[0]/ses[0]/wnd[0]/tbar[0]/okcd']",
        "/GuiSession/GuiMainWindow/GuiUserArea/*",
        "//GuiButton",
        "//*[@name='usr']",
        "//GuiButton[contains(@id, 'btn')]",
        "//*[contains(@text, 'a')]",
        "//*"
    ];

    /// <summary>
    /// Gets or sets the MSTest context, which receives the measured times.
    /// </summary>
    public TestContext TestContext { get; set; }

    [TestMethod(DisplayName = "Verify that both engines find the same controls on the simulator's form screen, and report their lookup times.")]
    public async Task SameMatchesTestAsync()
    {
        // Arrange: log on, open the form, and attach one session per engine to the same screen.
        using var simulator = SimulatorProcess.Start();
        using var factory = new WebApplicationFactory<Program>();
        using var client = TestDrivers.NewClient(factory);
        var legacy = await NewSessionAsync(client, XpathEngines.Legacy);
        var xpath3 = await NewSessionAsync(client, XpathEngines.Xpath3);

        // Both sessions share the SAP session, so one of them opens the form for both.
        await SetValueAsync(client, legacy, id: "wnd[0]/usr/txtRSYST-BNAME", text: "tester");
        await SetValueAsync(
            client,
            legacy,
            id: "wnd[0]/usr/pwdRSYST-BCODE",
            text: "simulator-only"
        );
        await client.SendVirtualKeyAsync(legacy, new SapVirtualKeyModel { VirtualKey = 0 });

        // Open the form with its transaction code.
        await SetValueAsync(client, legacy, id: "wnd[0]/tbar[0]/okcd", text: "/nFORM");
        await client.SendVirtualKeyAsync(legacy, new SapVirtualKeyModel { VirtualKey = 0 });

        // Compare every locator on the same unchanged screen.
        foreach (var xpath in Locators)
        {
            // Act: find the same controls with each engine.
            var (legacyIds, legacyTime) = await FindIdsAsync(client, legacy, xpath);
            var (xpath3Ids, xpath3Time) = await FindIdsAsync(client, xpath3, xpath);
            TestContext.WriteLine($"{xpath} | {legacyIds.Length} | {legacyTime:F1} ms | {xpath3Time:F1} ms");

            // Assert: the controls and their order are equal, and the locator found something.
            Assert.IsNotEmpty(legacyIds);
            Assert.AreSequenceEqual(legacyIds, xpath3Ids);
        }
    }

    [TestMethod(DisplayName = "Verify that Xpath3 finds children, parents and siblings from a located element on the simulator.")]
    public async Task RelativeStepsTestAsync()
    {
        // Arrange: attach to the logon screen and find the user field.
        using var simulator = SimulatorProcess.Start();
        using var factory = new WebApplicationFactory<Program>();
        using var client = TestDrivers.NewClient(factory);
        using var http = factory.CreateClient();
        var session = await NewSessionAsync(client, XpathEngines.Xpath3);
        var userField = await client.FindElementAsync(
            session,
            NewXpathLocator("//GuiTextField[@name='RSYST-BNAME']")
        );
        var elementUrl = $"session/{session}/element/{userField}";

        // Act: search from the field for its parent, a sibling and itself.
        var parentId = await GetRelativeIdAsync(client, http, elementUrl, xpath: "..");
        var passwordId = await GetRelativeIdAsync(
            client,
            http,
            elementUrl,
            xpath: "../GuiPasswordField"
        );
        var currentId = await GetRelativeIdAsync(client, http, elementUrl, xpath: ".");

        // Assert: each step reaches the expected control.
        Assert.AreEqual("/app/con[0]/ses[0]/wnd[0]/usr", parentId);
        Assert.AreEqual("/app/con[0]/ses[0]/wnd[0]/usr/pwdRSYST-BCODE", passwordId);
        Assert.AreEqual("/app/con[0]/ses[0]/wnd[0]/usr/txtRSYST-BNAME", currentId);
    }

    // Finds the controls several times and returns their identifiers with the median time of one lookup.
    private static async Task<(string[] Ids, double Milliseconds)> FindIdsAsync(
        SapDriverClient client,
        string session,
        string xpath
    )
    {
        var locator = NewXpathLocator(xpath);
        var times = new List<double>();
        IList<string> references = [];

        // Measure the complete request, because this is what a client waits for.
        for (var i = 0; i < Repetitions; i++)
        {
            var clock = Stopwatch.StartNew();
            references = [.. await client.FindElementsAsync(session, locator)];
            times.Add(clock.Elapsed.TotalMilliseconds);
        }

        // Read the identifiers outside the measured time.
        var ids = new List<string>();

        // Keep the result order, because the test compares it.
        foreach (var reference in references)
        {
            ids.Add(await client.GetAttributeAsync(session, reference, "id"));
        }

        // The middle value ignores a single slow call.
        return ([.. ids], times.Order().ElementAt(Repetitions / 2));
    }

    // Finds one element from another element and returns its scripting identifier.
    private static async Task<string> GetRelativeIdAsync(
        SapDriverClient client,
        HttpClient http,
        string elementUrl,
        string xpath
    )
    {
        // The inspector client has no nested search, so call the route itself.
        using var response = await http.PostAsJsonAsync(
            $"{elementUrl}/element",
            NewXpathLocator(xpath)
        );
        var answer = await response.Content.ReadFromJsonAsync<JsonObject>();
        var reference = (string)answer["value"].AsObject().Single().Value;

        // The session identifier is the second segment of the element route.
        return await client.GetAttributeAsync(
            elementUrl.Split('/')[1],
            reference,
            "id"
        );
    }

    // Attaches a driver session that uses the given engine.
    private static Task<string> NewSessionAsync(SapDriverClient client, string engine)
    {
        var options = new JsonObject
        {
            ["systemName"] = "SIM",
            ["xpathEngine"] = engine
        };

        // The simulator publishes one system, so its name selects the session.
        return client.NewSessionAsync(new JsonObject { [SapCapabilities.Options] = options });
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

    // Finds a control by its scripting identifier and replaces its text.
    private static async Task SetValueAsync(
        SapDriverClient client,
        string session,
        string id,
        string text
    )
    {
        var locator = new LocationStrategyModel
        {
            Using = LocationStrategyModel.SapId,
            Value = id
        };
        var reference = await client.FindElementAsync(session, locator);

        // Replace the text through the driver, as a client does.
        await client.SetValueAsync(session, reference, text);
    }
}
