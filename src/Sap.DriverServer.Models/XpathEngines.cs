using System;

namespace Sap.DriverServer.Models;

/// <summary>
/// Names the XPath engines that can resolve the locators of a session.
/// </summary>
public static class XpathEngines
{
    #region *** Constants    ***

    /// <summary>
    /// The original engine. It walks the live tree for simple paths and evaluates the others as XPath 1.0.
    /// </summary>
    /// <remarks>
    /// Deprecated. It stays the default for one release so existing flows can be tested on the new engine.
    /// </remarks>
    public const string Legacy = nameof(Legacy);

    /// <summary>
    /// The G4.Sap.Xpath engine. It evaluates the complete locator as XPath 3.1.
    /// </summary>
    public const string Xpath3 = nameof(Xpath3);

    #endregion

    #region *** Methods      ***

    /// <summary>
    /// Finds the engine constant that matches a name written in any letter case.
    /// </summary>
    /// <param name="name">The engine name from a capability, a setting or the command line.</param>
    /// <returns>The matching constant, or null when no engine has that name.</returns>
    public static string FindEngine(string name)
    {
        // Compare without case so "xpath3" from a command line selects the same engine as "Xpath3".
        if (Legacy.Equals(value: name, comparisonType: StringComparison.OrdinalIgnoreCase))
        {
            return Legacy;
        }

        // Report an unknown name as null so each caller can choose between a default and an error.
        return Xpath3.Equals(value: name, comparisonType: StringComparison.OrdinalIgnoreCase)
            ? Xpath3
            : null;
    }

    /// <summary>
    /// Creates the message that rejects an unknown engine name.
    /// </summary>
    /// <param name="name">The rejected name.</param>
    /// <returns>The message, which lists the supported names.</returns>
    public static string NewUnsupportedMessage(string name)
    {
        return $"The XPath engine '{name}' is not supported. Use '{Legacy}' or '{Xpath3}'.";
    }

    #endregion
}
