using Sap.DriverServer.Models;

namespace Sap.DriverServer.Domain;

/// <summary>
/// Describes one locator search for <see cref="ElementLocator.NewSearch"/>.
/// </summary>
/// <remarks>
/// The nodes belong to the scripting operation that created them, so the model never leaves that operation.
/// </remarks>
public class ElementSearchModel
{
    #region *** Properties   ***

    /// <summary>
    /// Gets or sets the <c>GuiApplication</c> node, used to resolve absolute identifiers.
    /// </summary>
    public ISapGuiNode Application { get; set; }

    /// <summary>
    /// Gets or sets the session or the parent element that scopes the search.
    /// </summary>
    public ISapGuiNode Context { get; set; }

    /// <summary>
    /// Gets or sets the engine for XPath locators: one of the <see cref="XpathEngines"/> names.
    /// </summary>
    public string Engine { get; set; } = XpathEngines.Legacy;

    /// <summary>
    /// Gets or sets a value indicating whether the search starts from a located element. False means a search in
    /// the whole session, where <c>./X</c> has no element to start from.
    /// </summary>
    public bool IsElement { get; set; }

    /// <summary>
    /// Gets or sets the W3C locator.
    /// </summary>
    public LocationStrategyModel Locator { get; set; }

    /// <summary>
    /// Gets or sets how long the <see cref="XpathEngines.Xpath3"/> engine may read the SAP GUI tree.
    /// </summary>
    public int TimeoutMilliseconds { get; set; } = new SapDriverSettings().ComCallTimeoutMilliseconds;

    #endregion
}
