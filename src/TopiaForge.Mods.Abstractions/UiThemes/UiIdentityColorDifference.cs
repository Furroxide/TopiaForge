using System;

namespace TopiaForge.Mods
{
    internal enum UiIdentityVision
    {
        Normal,
        Protanopia,
        Deuteranopia,
        Tritanopia,
    }

    internal readonly struct UiIdentityLab
    {
        internal UiIdentityLab(double lightness, double a, double b)
        {
            Lightness = lightness;
            A = a;
            B = b;
        }

        internal double Lightness { get; }
        internal double A { get; }
        internal double B { get; }
    }

    internal readonly struct UiIdentityColorSample
    {
        internal UiIdentityColorSample(UiThemeColor color, UiIdentityLab lab)
        {
            Color = color;
            Lab = lab;
        }

        internal UiThemeColor Color { get; }
        internal UiIdentityLab Lab { get; }
    }

    internal static class UiIdentityColorDifference
    {
        private const double RadiansPerDegree = Math.PI / 180d;
        private const double ReferenceChromaPower = 6103515625d; // 25^7

        internal static UiIdentityColorSample Sample(UiThemeColor color, UiIdentityVision vision)
        {
            var linear = new LinearRgb(UiThemeColors.LinearChannel(color.R),
                UiThemeColors.LinearChannel(color.G), UiThemeColors.LinearChannel(color.B));
            var simulated = Simulate(linear, vision);
            return new UiIdentityColorSample(vision == UiIdentityVision.Normal ? color : simulated.Encode(), simulated.ToLab());
        }

        // Machado, Oliveira and Fernandes (2009), severity 1.0, https://doi.org/10.1109/TVCG.2009.113
        private static LinearRgb Simulate(LinearRgb linear, UiIdentityVision vision) => vision switch
        {
            UiIdentityVision.Normal => linear,
            UiIdentityVision.Protanopia => linear.Transform(
                0.152286d, 1.052583d, -0.204868d,
                0.114503d, 0.786281d, 0.099216d,
                -0.003882d, -0.048116d, 1.051998d),
            UiIdentityVision.Deuteranopia => linear.Transform(
                0.367322d, 0.860646d, -0.227968d,
                0.280085d, 0.672501d, 0.047413d,
                -0.011820d, 0.042940d, 0.968881d),
            UiIdentityVision.Tritanopia => linear.Transform(
                1.255528d, -0.076749d, -0.178779d,
                -0.078411d, 0.930809d, 0.147602d,
                0.004733d, 0.691367d, 0.303900d),
            _ => throw new ArgumentOutOfRangeException(nameof(vision)),
        };

        // CIEDE2000 with unit weights. Sharma, Wu and Dalal (2005), https://doi.org/10.1002/col.20070
        internal static double Distance(UiIdentityLab first, UiIdentityLab second)
        {
            var meanChroma = (Chroma(first.A, first.B) + Chroma(second.A, second.B)) / 2d;
            var aWeight = 1d + 0.5d * (1d - ChromaContribution(meanChroma));
            var firstA = first.A * aWeight;
            var secondA = second.A * aWeight;
            var firstChroma = Chroma(firstA, first.B);
            var secondChroma = Chroma(secondA, second.B);
            var chromaProduct = firstChroma * secondChroma;
            var firstHue = Hue(firstA, first.B);
            var secondHue = Hue(secondA, second.B);
            var hueDelta = secondHue - firstHue;
            var hueSum = firstHue + secondHue;
            var meanHue = hueSum / 2d;

            if (chromaProduct == 0d)
            {
                hueDelta = 0d;
                meanHue = hueSum;
            }
            else if (Math.Abs(hueDelta) > 180d)
            {
                hueDelta += hueDelta < 0d ? 360d : -360d;
                meanHue += hueSum < 360d ? 180d : -180d;
            }

            var chroma = (firstChroma + secondChroma) / 2d;
            var lightnessDistance = (first.Lightness + second.Lightness) / 2d - 50d;
            var lightnessSquared = lightnessDistance * lightnessDistance;
            var lightnessScale = 1d + 0.015d * lightnessSquared / Math.Sqrt(20d + lightnessSquared);
            var chromaScale = 1d + 0.045d * chroma;
            var hueWeight = 1d - 0.17d * Cos(meanHue - 30d) + 0.24d * Cos(2d * meanHue) +
                0.32d * Cos(3d * meanHue + 6d) - 0.20d * Cos(4d * meanHue - 63d);
            var hueScale = 1d + 0.015d * chroma * hueWeight;
            var blueDistance = (meanHue - 275d) / 25d;
            var rotation = -2d * ChromaContribution(chroma) * Sin(60d * Math.Exp(-blueDistance * blueDistance));
            var deltaLightness = (second.Lightness - first.Lightness) / lightnessScale;
            var deltaChroma = (secondChroma - firstChroma) / chromaScale;
            var deltaHue = 2d * Math.Sqrt(chromaProduct) * Sin(hueDelta / 2d) / hueScale;
            return Math.Sqrt(deltaLightness * deltaLightness + deltaChroma * deltaChroma +
                deltaHue * deltaHue + rotation * deltaChroma * deltaHue);
        }

        private static double Chroma(double a, double b) => Math.Sqrt(a * a + b * b);

        private static double ChromaContribution(double chroma)
        {
            var power = Math.Pow(chroma, 7d);
            return Math.Sqrt(power / (power + ReferenceChromaPower));
        }

        private static double Hue(double a, double b)
        {
            var angle = Math.Atan2(b, a) / RadiansPerDegree;
            return angle < 0d ? angle + 360d : angle;
        }

        private static double Sin(double degrees) => Math.Sin(degrees * RadiansPerDegree);

        private static double Cos(double degrees) => Math.Cos(degrees * RadiansPerDegree);

        private readonly struct LinearRgb
        {
            private readonly double red;
            private readonly double green;
            private readonly double blue;

            internal LinearRgb(double red, double green, double blue)
            {
                this.red = red;
                this.green = green;
                this.blue = blue;
            }

            internal LinearRgb Transform(double rr, double rg, double rb, double gr, double gg, double gb,
                double br, double bg, double bb) =>
                new LinearRgb(Math.Clamp(Dot(rr, rg, rb), 0d, 1d),
                    Math.Clamp(Dot(gr, gg, gb), 0d, 1d),
                    Math.Clamp(Dot(br, bg, bb), 0d, 1d));

            internal UiIdentityLab ToLab()
            {
                // Linear sRGB to CIE XYZ (D65), then CIELAB.
                // https://www.w3.org/Graphics/Color/sRGB
                var x = LabAxis(Dot(0.4124564d, 0.3575761d, 0.1804375d) / 0.95047d);
                var y = LabAxis(Dot(0.2126729d, 0.7151522d, 0.0721750d));
                var z = LabAxis(Dot(0.0193339d, 0.1191920d, 0.9503041d) / 1.08883d);
                return new UiIdentityLab(116d * y - 16d, 500d * (x - y), 200d * (y - z));
            }

            internal UiThemeColor Encode() => new UiThemeColor(Encode(red), Encode(green), Encode(blue));

            private double Dot(double r, double g, double b) => r * red + g * green + b * blue;

            private static double LabAxis(double ratio) => ratio > 216d / 24389d
                ? Math.Pow(ratio, 1d / 3d)
                : (841d / 108d) * ratio + 4d / 29d;

            private static byte Encode(double linear)
            {
                var srgb = linear <= 0.0031308d ? linear * 12.92d : 1.055d * Math.Pow(linear, 1d / 2.4d) - 0.055d;
                return (byte)Math.Round(srgb * 255d);
            }
        }
    }
}
