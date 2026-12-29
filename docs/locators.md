# XPath Engines

The driver has two XPath engines. Each session uses one of them for its `xpath`, `tag name` and `css selector` locators. The `id` strategy and identifier CSS selectors call `findById` and work the same on both.

| Engine | What it does | Status |
| --- | --- | --- |
| `Legacy` | Reads simple paths from the live SAP tree and evaluates every other expression as XPath 1.0. | Deprecated. It is the default in this release. |
| `Xpath3` | Evaluates the complete locator as XPath 3.1 with the [G4.Sap.Xpath](https://github.com/g4-api/g4-xpath) library. | Planned as the default of a later release. |

## Select an engine

The driver uses the first value it finds in this order.

1. The `xpathEngine` member of `sap:options`, for one session.
2. The `--xpath-engine` argument of the server.
3. The `XpathEngine` setting in the `SapDriver` section of `appsettings.json`.
4. `Legacy`.

```json
{
    "capabilities": {
        "alwaysMatch": {
            "sap:options": {
                "systemName": "DEV",
                "xpathEngine": "Xpath3"
            }
        }
    }
}
```

```powershell
Sap.DriverServer.exe --port 5556 --xpath-engine Xpath3
```

Names work in any letter case. A session with an unknown name is rejected with `invalid argument` (HTTP 400). A server with an unknown name does not start.

## What Xpath3 adds

| Need | Locator |
| --- | --- |
| Ignore letter case | `//GuiButton[lower-case(@text) = 'save']` |
| Match a pattern | `//GuiTextField[matches(@name, '^RSYST-')]` |
| Accept several values | `//GuiButton[@text = ('Save', 'Post')]` |
| Find the parent of an element | `..` |
| Find a neighbor of an element | `../GuiTextField` |
| Find a direct child of an element | `./GuiButton` |

The last three locators start from an element, so send them to `/session/{s}/element/{e}/element`.

## Differences between the engines

Test your flows on `Xpath3` before it becomes the default. Most locators return the same controls in the same order. The following locators do not.

| Locator | `Legacy` | `Xpath3` |
| --- | --- | --- |
| `./X` from an element | Finds the element itself when it has type `X` | Finds the children of type `X` |
| `.` and `..` from an element | Do not find the element or its parent | Find the element and its parent |
| A locator that is not valid XPath, such as `//GuiButton[` | HTTP 400 `invalid selector` | HTTP 404 `no such element`, with the cause after `Reason:` |
| A locator that selects a value, such as `count(//GuiButton)` | HTTP 400 `invalid selector` | HTTP 404 `no such element`, with the cause after `Reason:` |

On `Xpath3`, a request for several elements also answers 404 when the locator is not valid. A valid locator without a match returns an empty list.

`Xpath3` blocks the functions that read files, web addresses or environment variables, such as `doc()`. They answer 404 with the cause.

## Lookup times

The times below are the median of 15 requests on the form screen of the [SAP GUI simulator](simulator.md), which has 38 controls. Real SAP systems were not measured.

| Locator | Matches | `Legacy` | `Xpath3` |
| --- | ---: | ---: | ---: |
| `//GuiOkCodeField[@id='/app/con[0]/ses[0]/wnd[0]/tbar[0]/okcd']` | 1 | 3 ms | 4 ms |
| `/GuiSession/GuiMainWindow/GuiUserArea/*` | 16 | 30 ms | 31 ms |
| `//GuiButton` | 6 | 67 ms | 68 ms |
| `//*[@name='usr']` | 1 | 79 ms | 79 ms |
| `//GuiButton[contains(@id, 'btn')]` | 6 | 127 ms | 71 ms |
| `//*[contains(@text, 'a')]` | 11 | 138 ms | 93 ms |

Most of the time goes to calls into SAP GUI. `Legacy` reads every attribute for the last two locators, and `Xpath3` reads only the attributes that the locator names.

`Xpath3` reads the tree on the SAP GUI thread and evaluates the locator on another one. A slow expression therefore does not block the other sessions.

## Write fast locators

1. Use the `id` strategy or `//Type[@id='/app/…']` when the identifier is stable. Both need one call to SAP GUI.
2. Write the full path when you can. A locator that starts with `//` visits every control of the session.
3. Search from a window or a container instead of the whole session.
