using System;
using System.Linq;

namespace TopiaForge.ModManager.Core
{
    /// <summary>
    /// The launch contract's safe identifiers. They name no manifest type, so the UI Gallery compiles this part with the
    /// save-copy record its front door page shows.
    /// </summary>
    internal static partial class LaunchContractValues
    {
        internal static string Token(string value, string name, int maximum = 128)
        {
            if (string.IsNullOrEmpty(value) || value.Length > maximum
                || !AsciiAlphaNumeric(value[0])
                || value.Any(c => !AsciiAlphaNumeric(c) && c != '.' && c != '-' && c != '_'))
                throw new ArgumentException("Invalid safe identifier.", name);
            return value;
        }

        private static bool AsciiAlphaNumeric(char value) =>
            (value >= 'A' && value <= 'Z') || (value >= 'a' && value <= 'z') || (value >= '0' && value <= '9');
    }
}
