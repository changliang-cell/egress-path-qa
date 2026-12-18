using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EgressPathQA.UI
{
    internal static class IconFactory
    {
        public static BitmapSource CreateEgressAuditIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                Brush emerald = new SolidColorBrush(Color.FromRgb(5, 150, 105));
                Brush darkGreen = new SolidColorBrush(Color.FromRgb(6, 78, 59));
                dc.DrawRoundedRectangle(emerald, new Pen(darkGreen, Math.Max(1.0, s * 0.05)), new Rect(s * 0.08, s * 0.14, s * 0.84, s * 0.72), s * 0.10, s * 0.10);

                Pen pathPen = new Pen(Brushes.White, Math.Max(1.4, s * 0.08))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };
                StreamGeometry g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(s * 0.22, s * 0.68), false, false);
                    ctx.LineTo(new Point(s * 0.45, s * 0.68), true, false);
                    ctx.LineTo(new Point(s * 0.45, s * 0.34), true, false);
                    ctx.LineTo(new Point(s * 0.76, s * 0.34), true, false);
                }
                g.Freeze();
                dc.DrawGeometry(null, pathPen, g);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(253, 224, 71)), null, new Point(s * 0.76, s * 0.34), s * 0.10, s * 0.10);
            }
            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv); bmp.Freeze(); return bmp;
        }

        public static BitmapSource CreateEgressGenIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                Brush teal = new SolidColorBrush(Color.FromRgb(13, 148, 136));
                Brush navy = new SolidColorBrush(Color.FromRgb(15, 23, 42));
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(204, 251, 241)), new Pen(navy, Math.Max(1.0, s * 0.05)), new Rect(s * 0.10, s * 0.12, s * 0.74, s * 0.72), s * 0.06, s * 0.06);
                dc.DrawLine(new Pen(teal, Math.Max(1.4, s * 0.08)), new Point(s * 0.22, s * 0.66), new Point(s * 0.66, s * 0.32));
                Point c = new Point(s * 0.74, s * 0.72);
                double r = s * 0.20;
                dc.DrawEllipse(teal, new Pen(Brushes.White, Math.Max(1.0, s * 0.05)), c, r, r);
                Pen p = new Pen(Brushes.White, Math.Max(1.2, s * 0.07)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(p, new Point(c.X - r * 0.45, c.Y), new Point(c.X + r * 0.45, c.Y));
                dc.DrawLine(p, new Point(c.X, c.Y - r * 0.45), new Point(c.X, c.Y + r * 0.45));
            }
            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv); bmp.Freeze(); return bmp;
        }

        public static BitmapSource CreateRulesFolderIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(251, 191, 36)), new Pen(new SolidColorBrush(Color.FromRgb(180, 83, 9)), Math.Max(1.0, s * 0.05)), new Rect(s * 0.10, s * 0.22, s * 0.80, s * 0.62), s * 0.06, s * 0.06);
            }
            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv); bmp.Freeze(); return bmp;
        }

        public static BitmapSource CreateReportIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                dc.DrawRoundedRectangle(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(30, 64, 175)), Math.Max(1.0, s * 0.06)), new Rect(s * 0.16, s * 0.10, s * 0.68, s * 0.80), s * 0.05, s * 0.05);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(5, 150, 105)), null, new Rect(s * 0.28, s * 0.44, s * 0.14, s * 0.34));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(2, 132, 199)), null, new Rect(s * 0.50, s * 0.28, s * 0.14, s * 0.50));
            }
            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv); bmp.Freeze(); return bmp;
        }
    }
}
