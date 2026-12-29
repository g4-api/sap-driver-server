using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

using G4.Xpath.Core;
using G4.Xpath.Sap;

using Microsoft.AspNetCore.Http;

using Sap.DriverServer.Models;

namespace Sap.DriverServer.Domain;

/// <summary>
/// Resolves XPath locators with the G4.Xpath.Sap engine and returns the matches in the driver's element model.
/// </summary>
/// <remarks>
/// A search has two stages. The first one reads the SAP GUI tree and runs on the scripting thread. The second one
/// evaluates the locator on the copied tree and runs on the caller's thread, because an evaluation cannot be
/// interrupted and one slow locator must not block the other sessions.
/// </remarks>
internal static class Xpath3Engine
{
    #region *** Constants    ***

    // Holds one resolver per read timeout, so later searches reuse the compiled locators. The timeout comes from
    // the server settings, so a process holds one or two entries.
    private static readonly ConcurrentDictionary<int, XPathResolver> Resolvers = new();

    #endregion

    #region *** Methods      ***

    /// <summary>
    /// Reads the part of the SAP GUI tree that a locator needs. Call it on the scripting thread.
    /// </summary>
    /// <param name="search">The search to prepare.</param>
    /// <param name="expression">The XPath form of the locator.</param>
    /// <returns>
    /// The second stage. It returns the matches, never calls SAP GUI and can run on any thread.
    /// </returns>
    /// <exception cref="SapDriverException">
    /// The locator is not valid. Both stages report it as "no such element" with the cause after <c>Reason:</c>.
    /// </exception>
    public static Func<IList<SapElementModel>> NewSearch(
        ElementSearchModel search,
        string expression
    )
    {
        // A session search starts above the session, so "//X" and "/GuiSession" keep their usual meaning.
        var locator = search.Locator;
        var resolver = Resolvers.GetOrAdd(search.TimeoutMilliseconds, NewResolver);
        var query = new XPathQuery
        {
            Element = new SapElement(search.Context, search.Application),
            Expression = expression,
            Scope = search.IsElement
                ? XPathScopes.Element
                : XPathScopes.Document
        };

        // Compile the locator and copy the tree while the SAP objects are still valid.
        var tree = InvokeStage(locator, () => resolver.ReadTree(query));

        // Leave the evaluation to the caller, because it needs no SAP object and must not block the scripting thread.
        return () => InvokeStage(locator, () => ConvertToModels(tree.FindElements()));
    }

    // Keeps only the identifier and the type of each match, so no SAP object leaves the engine.
    private static IList<SapElementModel> ConvertToModels(IReadOnlyList<XPathElement> matches)
    {
        return [.. matches.Select(i => new SapElementModel
        {
            SapId = i.Id,
            Type = i.Type
        })];
    }

    // Runs one stage and reports a locator the engine rejects as "no such element" with the cause. A client that
    // waits for an element keeps waiting, and a person still reads why nothing matched.
    // SAP GUI failures and timeouts keep propagating to the driver's own classification.
    private static T InvokeStage<T>(LocationStrategyModel locator, Func<T> stage)
    {
        try
        {
            return stage();
        }
        catch (Exception e) when (e is InvalidSelectorException or UnauthorizedAccessException)
        {
            // Name the locator as the client sent it, in the format of a plain miss.
            var message = "Unable to locate element: " +
                $"{{\"method\": \"{locator.Using}\", \"selector\":\"{locator.Value}\"}}. Reason: {e.Message}";

            // Answer with 404 instead of 400, so a client falls back as it does for a plain miss.
            throw new SapDriverException(
                WebDriverErrorCodes.NoSuchElement,
                errorKind: null,
                StatusCodes.Status404NotFound,
                message,
                data: null,
                innerException: e
            );
        }
    }

    // Creates a resolver that keeps the locator rules of the driver. Only the time limits a search, because the
    // Legacy engine never limited the number of controls.
    private static XPathResolver NewResolver(int timeoutMilliseconds)
    {
        return new XPathResolver(new XPathResolverOptions
        {
            MaximumNodes = int.MaxValue,
            Mode = XPathModes.Compatibility,
            Timeout = TimeSpan.FromMilliseconds(timeoutMilliseconds)
        });
    }

    #endregion

    #region *** Nested Types ***

    // Gives the engine access to one SAP object. The scripting host keeps ownership of the COM references.
    private sealed class SapElement(ISapGuiNode node, ISapGuiNode application) : ISapElement
    {
        // Resolves absolute identifiers for this object and for the objects it returns.
        private readonly ISapGuiNode _application = application;

        // Wraps the live object for the time of the first stage.
        private readonly ISapGuiNode _node = node;

        /// <inheritdoc />
        public string Id => _node.Id;

        /// <inheritdoc />
        public string Type => _node.Type;

        /// <inheritdoc />
        public ISapElement FindById(string id)
        {
            return NewElement(_application.FindById(id));
        }

        /// <inheritdoc />
        public IReadOnlyList<ISapElement> GetChildren()
        {
            return [.. _node.GetChildren().Select(NewElement)];
        }

        /// <inheritdoc />
        public ISapElement GetParent()
        {
            return NewElement(_node.GetNode("Parent"));
        }

        /// <inheritdoc />
        public string GetProperty(string name)
        {
            // An absent property reads as an empty string, which the engine treats as a missing attribute.
            return SapGuiNavigator.GetString(_node, propertyName: name);
        }

        // Wraps a related object, or keeps null when SAP GUI returned none.
        private SapElement NewElement(ISapGuiNode related)
        {
            return related is null
                ? null
                : new SapElement(related, _application);
        }
    }

    #endregion
}
