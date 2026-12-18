using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FireCompartmentQA.UI
{
    internal static class IconFactory
    {
        public static BitmapSource CreateFireAuditIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                Brush crimson = new SolidColorBrush(Color.FromRgb(185, 28, 28));
                Brush darkRed = new SolidColorBrush(Color.FromRgb(127, 29, 29));
                Brush amber = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                Brush green = new SolidColorBrush(Color.FromRgb(16, 185, 129));
                Brush white = Brushes.White;

                // Shield body
                StreamGeometry shield = new StreamGeometry();
                using (StreamGeometryContext ctx = shield.Open())
                {
                    ctx.BeginFigure(new Point(s * 0.50, s * 0.08), true, true);
                    ctx.LineTo(new Point(s * 0.84, s * 0.22), true, false);
                    ctx.LineTo(new Point(s * 0.80, s * 0.58), true, false);
                    ctx.LineTo(new Point(s * 0.50, s * 0.88), true, false);
                    ctx.LineTo(new Point(s * 0.20, s * 0.58), true, false);
                    ctx.LineTo(new Point(s * 0.16, s * 0.22), true, false);
                }
                shield.Freeze();
                dc.DrawGeometry(crimson, new Pen(darkRed, Math.Max(1.0, s * 0.05)), shield);

                // Inner flame accent
                StreamGeometry flame = new StreamGeometry();
                using (StreamGeometryContext ctx = flame.Open())
                {
                    ctx.BeginFigure(new Point(s * 0.50, s * 0.24), true, true);
                    ctx.LineTo(new Point(s * 0.64, s * 0.46), true, false);
                    ctx.LineTo(new Point(s * 0.56, s * 0.68), true, false);
                    ctx.LineTo(new Point(s * 0.42, s * 0.68), true, false);
                    ctx.LineTo(new Point(s * 0.36, s * 0.48), true, false);
                }
                flame.Freeze();
                dc.DrawGeometry(amber, null, flame);

                // Green QA check badge
                Point center = new Point(s * 0.72, s * 0.72);
                double r = s * 0.22;
                dc.DrawEllipse(green, new Pen(white, Math.Max(1.0, s * 0.06)), center, r, r);

                Pen checkPen = new Pen(white, Math.Max(1.2, s * 0.075))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };
                StreamGeometry check = new StreamGeometry();
                using (StreamGeometryContext ctx = check.Open())
                {
                    ctx.BeginFigure(new Point(center.X - r * 0.46, center.Y + r * 0.02), false, false);
                    ctx.LineTo(new Point(center.X - r * 0.10, center.Y + r * 0.38), true, false);
                    ctx.LineTo(new Point(center.X + r * 0.48, center.Y - r * 0.32), true, false);
                }
                check.Freeze();
                dc.DrawGeometry(null, checkPen, check);
            }

            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        public static BitmapSource CreateSetupWizardIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                Brush slate = new SolidColorBrush(Color.FromRgb(30, 41, 59));
                Brush cFill = new SolidColorBrush(Color.FromRgb(150, 150, 150));
                Brush aFill = new SolidColorBrush(Color.FromRgb(203, 213, 225));
                Brush bFill = new SolidColorBrush(Color.FromRgb(100, 116, 139));
                Brush accent = new SolidColorBrush(Color.FromRgb(14, 165, 233));

                // 3 layered swatch cards representing C/A/B classes
                dc.DrawRoundedRectangle(aFill, new Pen(slate, Math.Max(1.0, s * 0.05)), new Rect(s * 0.12, s * 0.14, s * 0.56, s * 0.22), s * 0.04, s * 0.04);
                dc.DrawRoundedRectangle(cFill, new Pen(slate, Math.Max(1.0, s * 0.05)), new Rect(s * 0.18, s * 0.36, s * 0.56, s * 0.22), s * 0.04, s * 0.04);
                dc.DrawRoundedRectangle(bFill, new Pen(slate, Math.Max(1.0, s * 0.05)), new Rect(s * 0.24, s * 0.58, s * 0.56, s * 0.22), s * 0.04, s * 0.04);

                // Blue "+" setup gear circle
                Point center = new Point(s * 0.74, s * 0.72);
                double r = s * 0.21;
                dc.DrawEllipse(accent, new Pen(Brushes.White, Math.Max(1.0, s * 0.06)), center, r, r);
                Pen plusPen = new Pen(Brushes.White, Math.Max(1.2, s * 0.08))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                dc.DrawLine(plusPen, new Point(center.X - r * 0.48, center.Y), new Point(center.X + r * 0.48, center.Y));
                dc.DrawLine(plusPen, new Point(center.X, center.Y - r * 0.48), new Point(center.X, center.Y + r * 0.48));
            }

            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        public static BitmapSource CreateRulesFolderIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                Brush amber = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                Brush amberDark = new SolidColorBrush(Color.FromRgb(180, 83, 9));
                Brush slate = new SolidColorBrush(Color.FromRgb(30, 41, 59));

                dc.DrawRoundedRectangle(amberDark, null, new Rect(s * 0.12, s * 0.18, s * 0.34, s * 0.18), s * 0.06, s * 0.06);
                dc.DrawRoundedRectangle(amber, new Pen(amberDark, Math.Max(1.0, s * 0.05)), new Rect(s * 0.12, s * 0.28, s * 0.76, s * 0.54), s * 0.08, s * 0.08);
                dc.DrawRoundedRectangle(slate, new Pen(Brushes.White, Math.Max(1.0, s * 0.05)), new Rect(s * 0.42, s * 0.42, s * 0.44, s * 0.34), s * 0.06, s * 0.06);

                Pen bracePen = new Pen(Brushes.White, Math.Max(1.0, s * 0.055));
                dc.DrawLine(bracePen, new Point(s * 0.52, s * 0.53), new Point(s * 0.76, s * 0.53));
                dc.DrawLine(bracePen, new Point(s * 0.52, s * 0.65), new Point(s * 0.70, s * 0.65));
            }

            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        public static BitmapSource CreateReportIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                Brush blue = new SolidColorBrush(Color.FromRgb(37, 99, 235));
                Brush navy = new SolidColorBrush(Color.FromRgb(30, 41, 59));
                Brush light = new SolidColorBrush(Color.FromRgb(239, 246, 255));

                dc.DrawRoundedRectangle(light, new Pen(blue, Math.Max(1.0, s * 0.06)), new Rect(s * 0.12, s * 0.14, s * 0.76, s * 0.72), s * 0.08, s * 0.08);
                dc.DrawRoundedRectangle(navy, null, new Rect(s * 0.12, s * 0.14, s * 0.76, s * 0.18), s * 0.06, s * 0.06);

                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(220, 38, 38)), null, new Rect(s * 0.24, s * 0.46, s * 0.12, s * 0.30));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(245, 158, 11)), null, new Rect(s * 0.44, s * 0.38, s * 0.12, s * 0.38));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(16, 185, 129)), null, new Rect(s * 0.64, s * 0.54, s * 0.12, s * 0.22));
            }

            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        public static BitmapSource CreateFormulaAnnotateIcon(int size)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                double s = size;
                Brush blueprintBg = new SolidColorBrush(Color.FromRgb(239, 246, 255));
                Brush navy = new SolidColorBrush(Color.FromRgb(30, 58, 138));
                Brush accentBlue = new SolidColorBrush(Color.FromRgb(2, 132, 199));
                Brush dimStroke = new SolidColorBrush(Color.FromRgb(71, 85, 105));

                // Polygon floor-plan blueprint shape
                StreamGeometry poly = new StreamGeometry();
                using (StreamGeometryContext ctx = poly.Open())
                {
                    ctx.BeginFigure(new Point(s * 0.14, s * 0.16), true, true);
                    ctx.LineTo(new Point(s * 0.84, s * 0.16), true, false);
                    ctx.LineTo(new Point(s * 0.84, s * 0.56), true, false);
                    ctx.LineTo(new Point(s * 0.54, s * 0.56), true, false);
                    ctx.LineTo(new Point(s * 0.54, s * 0.82), true, false);
                    ctx.LineTo(new Point(s * 0.14, s * 0.82), true, false);
                }
                poly.Freeze();
                dc.DrawGeometry(blueprintBg, new Pen(navy, Math.Max(1.1, s * 0.06)), poly);

                // Dimension / formula lines inside polygon
                Pen innerPen = new Pen(dimStroke, Math.Max(1.0, s * 0.055))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                dc.DrawLine(innerPen, new Point(s * 0.24, s * 0.34), new Point(s * 0.66, s * 0.34));
                dc.DrawLine(innerPen, new Point(s * 0.24, s * 0.50), new Point(s * 0.48, s * 0.50));

                // Blue "=" badge at bottom-right
                Point center = new Point(s * 0.72, s * 0.72);
                double r = s * 0.23;
                dc.DrawEllipse(accentBlue, new Pen(Brushes.White, Math.Max(1.0, s * 0.06)), center, r, r);

                Pen eqPen = new Pen(Brushes.White, Math.Max(1.2, s * 0.085))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                dc.DrawLine(eqPen, new Point(center.X - r * 0.44, center.Y - r * 0.22), new Point(center.X + r * 0.44, center.Y - r * 0.22));
                dc.DrawLine(eqPen, new Point(center.X - r * 0.44, center.Y + r * 0.22), new Point(center.X + r * 0.44, center.Y + r * 0.22));
            }

            RenderTargetBitmap bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }
    }
}
