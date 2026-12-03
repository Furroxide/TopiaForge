using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using TopiaForge.ModManager;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery;
using TopiaForge.UiGallery.Pages;

public static class IdentityReportCaptureCases
{
    public static SortedDictionary<string, (int Snapshots, int VisibleGroups, string TreeSha256)> Run()
    {
        var cases = new SortedDictionary<string, (int, int, string)>(StringComparer.Ordinal);
        foreach (var scheme in new[] { TopiaForgeScheme.Paper, TopiaForgeScheme.Hud })
        foreach (var sample in new[] { false, true })
        foreach (var high in new[] { false, true })
        {
            var opened = new UiHost(high);
            var activated = new List<string>();
            var report = new IdentityGalleryReport(opened, scheme, sample, () => activated.Add("swatches"),
                () => activated.Add("fallback"));
            var window = opened.Report!;
            report.Show();
            Require(report.IsOpen, "Showing the real report opens the captured window.");
            var controls = window.Content.Children[0].Children;
            Require(controls.Select(button => button.Caption).SequenceEqual(new[] { "Swatches and mask", "Palette change" }) &&
                controls.All(button => button.ButtonStyle == TopiaForgeButtonStyle.Outline),
                "Both outline navigation controls are authored in their visible order.");
            foreach (var button in controls) button.Activate!();
            Require(activated.SequenceEqual(new[] { "swatches", "fallback" }), "Both report controls route to the exposed pages.");

            foreach (var size in new[] { (1920, 1080), (2560, 1440) })
            foreach (var uiScale in new[] { 1, 2 })
            {
                var palette = sample ? "survival" : "kit";
                var chrome = scheme == TopiaForgeScheme.Hud ? "kit-hud" : "kit-paper";
                var key = FormattableString.Invariant($"{palette}/{chrome}/{(high ? "high" : "standard")}/{size.Item1}x{size.Item2}/{uiScale}");
                var capture = new IdentityReportCapture(window, size.Item1, size.Item2, uiScale, high);
                cases.Add(key, Verify(key, capture, sample, high, size.Item1, size.Item2, uiScale));
            }

            report.Close();
            Require(!report.IsOpen, "Closing the real report closes its captured window.");
        }

        return cases;
    }

    private static (int Snapshots, int VisibleGroups, string TreeSha256) Verify(string key, IdentityReportCapture capture,
        bool sample, bool high, int width, int height, int uiScale)
    {
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var fullyVisible = new HashSet<string>(StringComparer.Ordinal);
        var painted = new Dictionary<string, UiCapturedNode>(StringComparer.Ordinal);
        var snapshots = 0;
        foreach (var snapshot in capture.Read())
        {
            var issues = snapshot.CheckAccessibility();
            Require(issues.Count == 0, key + ": " +
                string.Join(", ", issues.Select(issue => issue.Kind + " at " + issue.Path)));
            foreach (var node in snapshot.Nodes)
            {
                painted.TryAdd(node.Path, node);
                if (node.IsRendered && !node.Clipped) fullyVisible.Add(node.Path);
            }

            Require(snapshot.Nodes.Count(node => node.Kind is "Button" or "CloseButton" && node.IsRendered && !node.Clipped) == 3,
                key + " keeps all three hit targets visible while scrolling.");
            digest.AppendData(JsonSerializer.SerializeToUtf8Bytes(snapshot.Nodes.Select(node => new
            {
                node.Path, node.Kind, node.Text, node.SemanticLabel, node.ThemeId, node.InkColor, node.FillColor,
                X = Math.Round(node.X, 3), Y = Math.Round(node.Y, 3), Width = Math.Round(node.Width, 3),
                Height = Math.Round(node.Height, 3), TextHeight = Math.Round(node.TextHeightPixels, 3),
                Contrast = Math.Round(node.ContrastRatio, 5), node.IsRendered, node.Clipped, node.Decorative,
            })));
            snapshots++;
        }

        var report = IdentityGalleryPalette.For(sample);
        const string body = "/window/scroll/body";
        Read("/window/title", sample ? "Survival identity palette" : "Kit identity palette");
        Read(body + "/0", "Color vision");
        Header(1, "Identity");
        var row = 2;
        var border = (high ? 3f : 2f) * (float)Math.Sqrt(width / 1920d * (height / 1080d)) * uiScale;
        foreach (var identity in report.Entries)
        {
            var path = body + "/" + row;
            Read(path + "/0", FormattableString.Invariant($"{identity.Number}  {identity.Name}"));
            var values = new[] { identity.Normal, identity.Protanopia, identity.Deuteranopia, identity.Tritanopia };
            for (var condition = 0; condition < values.Length; condition++)
            {
                var cell = path + "/" + (condition + 1);
                var expected = "#" + values[condition].ToString("X6", CultureInfo.InvariantCulture);
                Read(cell + "/1", expected);
                var edge = Read(cell + "/0/0", "Swatch boundary");
                var color = Read(cell + "/0/1", "Compared color");
                Require(color.FillColor == expected &&
                    Math.Abs(color.X - edge.X - border) < 0.001f && Math.Abs(color.Y - edge.Y - border) < 0.001f &&
                    Math.Abs(edge.Width - color.Width - border * 2f) < 0.001f &&
                    Math.Abs(edge.Height - color.Height - border * 2f) < 0.001f,
                    key + " preserves the exact sampled color and its themed boundary at " + cell + ".");
            }
            row++;
        }

        Read(body + "/" + row++, "Pair separation · ΔE00");
        Header(row++, "Identity pair");
        var names = report.Entries.ToDictionary(identity => identity.Id, identity => identity.Name, StringComparer.Ordinal);
        foreach (var pair in report.Pairs)
        {
            var path = body + "/" + row;
            Read(path + "/0", names[pair.FirstId] + " / " + names[pair.SecondId]);
            var values = new[] { pair.Normal, pair.Protanopia, pair.Deuteranopia, pair.Tritanopia };
            for (var condition = 0; condition < values.Length; condition++)
            {
                var distance = values[condition].ToString("F2", CultureInfo.InvariantCulture);
                if (condition != 0 && pair.IsWeak && values[condition] < 10d) distance += " Weak";
                Read(path + "/" + (condition + 1), distance);
            }
            row++;
        }

        Require(snapshots > 1 || sample && uiScale == 1, key + " scrolls to the lower pair rows when needed.");
        Require(painted.Values.All(node => node.Text.Length == 0 || fullyVisible.Contains(node.Path)),
            key + " shows every measured label whole at least once.");
        return (snapshots, fullyVisible.Count, Convert.ToHexString(digest.GetHashAndReset()));

        UiCapturedNode Read(string path, string expected)
        {
            if (!painted.TryGetValue(path, out var node) || !fullyVisible.Contains(path) || node.SemanticLabel != expected ||
                (node.Text.Length > 0 && node.Text != expected))
                throw new InvalidOperationException(key + " displays '" + expected + "' at " + path + ".");
            return node;
        }

        void Header(int index, string first)
        {
            var headings = new[] { first, "Normal", "Protanopia", "Deuteranopia", "Tritanopia" };
            for (var condition = 0; condition < headings.Length; condition++)
                Read(body + "/" + index + "/" + condition, headings[condition]);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
