using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using Sap.DriverServer.Domain.UnitTests.Support;
using Sap.DriverServer.Inspector.Models;
using Sap.DriverServer.Inspector.Services;

namespace Sap.DriverServer.Domain.UnitTests
{
    public partial class SimulatorEndToEndTests
    {
        [TestMethod(DisplayName = "Verify that the reported rectangle of an ALV cell contains that cell on screen, before and after scrolling.")]
        public async Task CellPositionsTestAsync()
        {
            // Arrange: open the ALV test lab; the driver does not offer the position members, so they are read directly.
            using var simulator = SimulatorProcess.Start();
            using var factory = new WebApplicationFactory<Program>();
            using var client = TestDrivers.NewClient(factory);
            using var host = NewScriptingHost();
            var inspector = new InspectorService(host);
            var sessionId = await NewLoggedOnSessionAsync(client);
            await RunCommandAsync(client, sessionId, "/nZSIM_ALV");

            // Act: hit-test the centres of two cells, scroll the first one away, and do the same for a far row.
            var first = await GetCellAtCenterAsync(
                client,
                sessionId,
                inspector,
                row: 0,
                column: "CARRID"
            );
            var second = await GetCellAtCenterAsync(
                client,
                sessionId,
                inspector,
                row: 2,
                column: "CONNID"
            );
            var hidden = GetPart(inspector, AlvGridId, "Cell", 400, "CARRID");
            await SetAsync(client, sessionId, AlvGridId, "firstVisibleRow", 400);
            var far = await GetCellAtCenterAsync(
                client,
                sessionId,
                inspector,
                row: 400,
                column: "CARRID"
            );
            var scrolledAway = GetPart(inspector, AlvGridId, "Cell", 0, "CARRID");
            var firstVisibleRow = await ReadAsync(client, sessionId, AlvGridId, "FirstVisibleRow");
            var title = InvokeMember(
                inspector,
                AlvGridId,
                MemberInvocation.Method,
                "GetDisplayedColumnTitle",
                "CARRID"
            );

            // Assert: the simulator finds each cell at its own rectangle, and reading an invisible cell scrolls nothing.
            Assert.AreEqual("Cell(0,CARRID)", first);
            Assert.AreEqual("Cell(2,CONNID)", second);
            Assert.AreEqual("Cell(400,CARRID)", far);
            Assert.AreEqual((0, 0, 0, 0), hidden);
            Assert.AreEqual((0, 0, 0, 0), scrolledAway);
            Assert.AreEqual("400", firstVisibleRow);
            Assert.AreEqual("Airline", title);
        }

        [TestMethod(DisplayName = "Verify that tree nodes are reported from top to bottom, indented by level, and without a size in a closed folder.")]
        public async Task NodePositionsTestAsync()
        {
            // Arrange: open the tree test lab with the root and the first airline open in the simple tree.
            using var simulator = SimulatorProcess.Start();
            using var factory = new WebApplicationFactory<Program>();
            using var client = TestDrivers.NewClient(factory);
            using var host = NewScriptingHost();
            var inspector = new InspectorService(host);
            var sessionId = await NewLoggedOnSessionAsync(client);
            await RunCommandAsync(client, sessionId, "/nZSIM_TREES");
            await CallAsync(
                client,
                sessionId,
                SimpleTreeId,
                "expandNode",
                Pad(1)
            );
            await CallAsync(
                client,
                sessionId,
                SimpleTreeId,
                "expandNode",
                Pad(2)
            );

            // Act: read every node in display order, then close the airline and read one of its flights again.
            var keys = await CallListAsync(client, sessionId, SimpleTreeId, "getAllNodeKeys");
            var nodes = keys.Select(i => GetPart(inspector, SimpleTreeId, "Node", i)).ToList();
            var treeHeight = int.Parse(
                await ReadAsync(client, sessionId, SimpleTreeId, "Height"),
                CultureInfo.InvariantCulture
            );
            var isOpen = InvokeMember(
                inspector,
                SimpleTreeId,
                MemberInvocation.Method,
                "IsFolderExpanded",
                Pad(2)
            );
            var isLeafOpen = InvokeMember(
                inspector,
                SimpleTreeId,
                MemberInvocation.Method,
                "IsFolderExpanded",
                Pad(5)
            );
            await CallAsync(
                client,
                sessionId,
                SimpleTreeId,
                "collapseNode",
                Pad(2)
            );
            var isClosed = InvokeMember(
                inspector,
                SimpleTreeId,
                MemberInvocation.Method,
                "IsFolderExpanded",
                Pad(2)
            );
            var hidden = GetPart(
                inspector,
                SimpleTreeId,
                "Node",
                Pad(5)
            );

            // Assert: root, airline, and flight are indented step by step, and no line overlaps the next one.
            Assert.HasCount(7, nodes);
            Assert.IsLessThan(nodes[1].Left, nodes[0].Left);
            Assert.IsLessThan(nodes[2].Left, nodes[1].Left);
            foreach (var (upper, lower) in nodes.Zip(nodes.Skip(1)))
            {
                Assert.IsGreaterThan(0, upper.Width);
                Assert.IsLessThanOrEqualTo(lower.Top, upper.Top + upper.Height);
            }

            Assert.IsLessThanOrEqualTo(treeHeight, nodes[^1].Top + nodes[^1].Height);
            Assert.AreEqual(("true", "false", "false"), (isOpen, isLeafOpen, isClosed));
            Assert.AreEqual((0, 0, 0, 0), hidden);
        }

        [TestMethod(DisplayName = "Verify that the items of a list and a column tree lie side by side in the line of their node.")]
        public async Task ItemPositionsTestAsync()
        {
            // Arrange: open the tree test lab with the root open in both trees.
            using var simulator = SimulatorProcess.Start();
            using var factory = new WebApplicationFactory<Program>();
            using var client = TestDrivers.NewClient(factory);
            using var host = NewScriptingHost();
            var inspector = new InspectorService(host);
            var sessionId = await NewLoggedOnSessionAsync(client);
            await RunCommandAsync(client, sessionId, "/nZSIM_TREES");

            foreach (var (tree, names) in new[] { (ColumnTreeId, ExpectedColumnNames), (ListTreeId, ["1", "2", "3"]) })
            {
                await CallAsync(
                    client,
                    sessionId,
                    tree,
                    "expandNode",
                    Pad(1)
                );
                await CallAsync(
                    client,
                    sessionId,
                    tree,
                    "expandNode",
                    Pad(2)
                );

                // Act: read the line of a flight and its three items.
                var node = GetPart(
                    inspector,
                    tree,
                    "Node",
                    Pad(5)
                );
                var items = names.Select(i => GetPart(
                    inspector,
                    tree,
                    "Item",
                    Pad(5),
                    i
                )).ToList();

                // Assert: the items follow each other from left to right inside the line.
                Assert.IsTrue(
                    items.All(i => i.Width > 0 && i.Top >= node.Top && i.Top + i.Height <= node.Top + node.Height),
                    tree
                );
                Assert.IsLessThanOrEqualTo(items[1].Left, items[0].Left + items[0].Width);
                Assert.IsLessThanOrEqualTo(items[2].Left, items[1].Left + items[1].Width);
            }
        }

        [TestMethod(DisplayName = "Verify that setting topNode scrolls a tree, and that nodes above the edge lose their size.")]
        public async Task TopNodeTestAsync()
        {
            // Arrange: open every folder of the simple tree, which is too low to show all of its nodes.
            using var simulator = SimulatorProcess.Start();
            using var factory = new WebApplicationFactory<Program>();
            using var client = TestDrivers.NewClient(factory);
            using var host = NewScriptingHost();
            var inspector = new InspectorService(host);
            var sessionId = await NewLoggedOnSessionAsync(client);
            await RunCommandAsync(client, sessionId, "/nZSIM_TREES");
            foreach (var number in Enumerable.Range(1, 4))
            {
                await CallAsync(
                    client,
                    sessionId,
                    SimpleTreeId,
                    "expandNode",
                    Pad(number)
                );
            }

            // Act: read the top node, bring the first airline to the edge, and read the root and the airline again.
            var before = InvokeMember(
                inspector,
                SimpleTreeId,
                MemberInvocation.GetProperty,
                "TopNode"
            );
            var airlineBefore = GetPart(
                inspector,
                SimpleTreeId,
                "Node",
                Pad(2)
            );
            InvokeMember(
                inspector,
                SimpleTreeId,
                MemberInvocation.SetProperty,
                "TopNode",
                Pad(2)
            );
            var after = InvokeMember(
                inspector,
                SimpleTreeId,
                MemberInvocation.GetProperty,
                "TopNode"
            );
            var airlineAfter = GetPart(
                inspector,
                SimpleTreeId,
                "Node",
                Pad(2)
            );
            var root = GetPart(
                inspector,
                SimpleTreeId,
                "Node",
                Pad(1)
            );

            // Assert: the airline moved up to the edge, and the root is out of sight.
            Assert.AreEqual(Pad(1), before);
            Assert.AreEqual(Pad(2), after);
            Assert.IsLessThan(airlineBefore.Top, airlineAfter.Top);
            Assert.AreEqual((0, 0, 0, 0), root);
        }

        // Hit-tests the centre of a cell's reported rectangle and returns the simulator's description of what is there.
        private static async Task<string> GetCellAtCenterAsync(
            SapDriverClient client,
            string sessionId,
            InspectorService inspector,
            int row,
            string column
        )
        {
            // The rectangle is relative to the grid, so the grid's own place completes it.
            var cell = GetPart(inspector, AlvGridId, "Cell", row, column);
            var grid = await client.GetRectAsync(
                sessionId,
                await FindAsync(client, sessionId, AlvGridId)
            );
            var hit = await client.FindElementAtAsync(
                sessionId,
                grid.X + cell.Left + (cell.Width / 2),
                grid.Y + cell.Top + (cell.Height / 2)
            );

            return hit.InnerObject;
        }

        // Reads the rectangle of a cell, a node, or an item through its four members.
        private static (
            int Left,
            int Top,
            int Width,
            int Height
        ) GetPart(InspectorService inspector, string id, string kind, params object[] arguments)
        {
            // Each edge is a call of its own, as in SAP GUI.
            return (Read("Left"), Read("Top"), Read("Width"), Read("Height"));

            int Read(string edge)
            {
                return int.Parse(
                    InvokeMember(
                        inspector,
                        id,
                        MemberInvocation.Method,
                        $"Get{kind}{edge}",
                        arguments
                    ),
                    CultureInfo.InvariantCulture
                );
            }
        }
    }
}
