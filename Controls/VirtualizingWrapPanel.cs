// 文件路径：Controls/VirtualizingWrapPanel.cs
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ClssPicLearning.Controls
{
    public class VirtualizingWrapPanel : VirtualizingPanel, IScrollInfo
    {
        private Size _extent = new Size(0, 0);
        private Size _viewport = new Size(0, 0);
        private Point _offset = new Point(0, 0);
        private ScrollViewer _scrollOwner;
        private bool _canVerticallyScroll;
        private bool _canHorizontallyScroll;

        protected override Size MeasureOverride(Size availableSize)
        {
            if (InternalChildren.Count == 0)
            {
                _extent = new Size(0, 0);
                return new Size(0, 0);
            }

            // 关键：处理 Infinity
            double width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
            double height = double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height;

            double x = 0, y = 0, lineHeight = 0;
            double maxWidth = 0;

            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var desired = child.DesiredSize;

                if (x + desired.Width > width && x > 0)
                {
                    y += lineHeight;
                    x = 0;
                    lineHeight = 0;
                }

                x += desired.Width;
                lineHeight = Math.Max(lineHeight, desired.Height);
                maxWidth = Math.Max(maxWidth, x);
            }

            _extent = new Size(maxWidth, y + lineHeight);

            // 关键：返回可用大小的子集，绝不返回 Infinity
            return new Size(
                Math.Min(maxWidth, width),
                Math.Min(y + lineHeight, height)
            );
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (InternalChildren.Count == 0) return finalSize;

            double x = 0, y = 0, lineHeight = 0;

            foreach (UIElement child in InternalChildren)
            {
                var desired = child.DesiredSize;

                if (x + desired.Width > finalSize.Width && x > 0)
                {
                    y += lineHeight;
                    x = 0;
                    lineHeight = 0;
                }

                child.Arrange(new Rect(x, y, desired.Width, desired.Height));
                x += desired.Width;
                lineHeight = Math.Max(lineHeight, desired.Height);
            }

            return finalSize;
        }

        // IScrollInfo 实现
        public bool CanVerticallyScroll { get => _canVerticallyScroll; set => _canVerticallyScroll = value; }
        public bool CanHorizontallyScroll { get => _canHorizontallyScroll; set => _canHorizontallyScroll = value; }
        public double ExtentHeight => _extent.Height;
        public double ExtentWidth => _extent.Width;
        public double ViewportHeight => _viewport.Height;
        public double ViewportWidth => _viewport.Width;
        public double HorizontalOffset => _offset.X;
        public double VerticalOffset => _offset.Y;
        public ScrollViewer ScrollOwner { get => _scrollOwner; set => _scrollOwner = value; }

        public void LineUp() => SetVerticalOffset(VerticalOffset - 16);
        public void LineDown() => SetVerticalOffset(VerticalOffset + 16);
        public void LineLeft() => SetHorizontalOffset(HorizontalOffset - 16);
        public void LineRight() => SetHorizontalOffset(HorizontalOffset + 16);
        public void PageUp() => SetVerticalOffset(VerticalOffset - ViewportHeight);
        public void PageDown() => SetVerticalOffset(VerticalOffset + ViewportHeight);
        public void PageLeft() => SetHorizontalOffset(HorizontalOffset - ViewportWidth);
        public void PageRight() => SetHorizontalOffset(HorizontalOffset + ViewportWidth);
        public void MouseWheelUp() => LineUp();
        public void MouseWheelDown() => LineDown();
        public void MouseWheelLeft() => LineLeft();
        public void MouseWheelRight() => LineRight();

        public void SetHorizontalOffset(double offset)
        {
            _offset.X = Math.Max(0, Math.Min(offset, ExtentWidth - ViewportWidth));
            InvalidateScrollInfo();
        }

        public void SetVerticalOffset(double offset)
        {
            _offset.Y = Math.Max(0, Math.Min(offset, ExtentHeight - ViewportHeight));
            InvalidateScrollInfo();
        }

        public Rect MakeVisible(Visual visual, Rect rectangle) => rectangle;

        private void InvalidateScrollInfo()
        {
            _scrollOwner?.InvalidateScrollInfo();
        }

        // 关键：重写 Viewport 和 Extent
        public void SetViewportSize(Size size)
        {
            _viewport = size;
        }
    }
}