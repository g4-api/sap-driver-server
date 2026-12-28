using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using Sap.DriverServer.Simulator.Simulation;

namespace Sap.DriverServer.Simulator.Scripting
{
    /// <summary>
    /// Simulates SAP's <c>GuiShell</c>: an ActiveX control (<c>shell</c>) whose kind is named by <see cref="SubType"/>.
    /// </summary>
    /// <remarks>
    /// Every shell reports the type <c>GuiShell</c>, as SAP GUI does; derived classes add the members of their kind.
    /// </remarks>
    [ComVisible(true)]
    public abstract class GuiShell : GuiVComponent
    {
        #region *** Constructors ***
        /// <summary>
        /// Initializes a new instance of the <see cref="GuiShell"/> class.
        /// </summary>
        /// <param name="element">The WPF control.</param>
        protected GuiShell(FrameworkElement element)
            : base(element)
        { }
        #endregion

        #region *** Properties   ***
        /// <summary>
        /// Gets the shell kind, such as <c>GridView</c> or <c>Tree</c>.
        /// </summary>
        public abstract string SubType { get; }

        /// <inheritdoc />
        public override string Type => nameof(GuiShell);
        #endregion

        #region *** Methods      ***
        /// <summary>
        /// Gets the part of the control that shows its scrolled contents, without headers and scroll bars.
        /// </summary>
        /// <returns>The part; null when the control was never shown.</returns>
        protected ScrollContentPresenter GetContentArea()
        {
            // Lay out first, because the part exists only after the control's template was applied.
            Element.UpdateLayout();

            return FindContentArea(Element);
        }

        /// <summary>
        /// Gets the rectangle of a part of the contents, such as a grid cell or a tree node.
        /// </summary>
        /// <param name="part">The element that shows the part; null when the part is not on screen.</param>
        /// <returns>The rectangle in physical pixels relative to the control; all zero when the part is not visible.</returns>
        /// <remarks>
        /// SAP documents the positions as client coordinates of the control, and does not say what it reports for a part
        /// that is scrolled away. The simulator reports no size then. A partly visible part keeps its full size.
        /// </remarks>
        protected (int Left, int Top, int Width, int Height) GetPartBounds(FrameworkElement part)
        {
            // Compare the part with the visible contents, so parts behind a header or a scroll bar do not count.
            var area = GetContentArea();
            var bounds = part is null
                ? Rect.Empty
                : ScriptingTree.GetScreenBounds(part);
            var visible = area is null
                ? Rect.Empty
                : ScriptingTree.GetScreenBounds(area);
            visible.Intersect(bounds);
            if (visible.IsEmpty || visible.Width <= 0 || visible.Height <= 0)
            {
                return (Left: 0, Top: 0, Width: 0, Height: 0);
            }

            // Round the edges like every other control does, then move them into the control's own coordinates.
            var left = (int)Math.Round(bounds.Left);
            var top = (int)Math.Round(bounds.Top);

            return (
                Left: left - ScreenLeft,
                Top: top - ScreenTop,
                Width: (int)Math.Round(bounds.Right) - left,
                Height: (int)Math.Round(bounds.Bottom) - top
            );
        }

        /// <summary>
        /// Raises a double click on the control, as if the user double-clicked its current item.
        /// </summary>
        protected void RaiseDoubleClick()
        {
            // Raise the same routed event a mouse double click produces, so the screen's handler runs.
            var arguments = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            {
                RoutedEvent = Control.MouseDoubleClickEvent
            };
            Element.RaiseEvent(arguments);
        }

        // Finds the first scrolled area below an element, depth first.
        private static ScrollContentPresenter FindContentArea(DependencyObject parent)
        {
            // Column headers and scroll bars contain no such area, so the first one holds the rows or nodes.
            if (parent is ScrollContentPresenter area)
            {
                return area;
            }

            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                var found = FindContentArea(VisualTreeHelper.GetChild(parent, index));
                if (found is not null)
                {
                    return found;
                }
            }

            return null;
        }
        #endregion
    }
}
