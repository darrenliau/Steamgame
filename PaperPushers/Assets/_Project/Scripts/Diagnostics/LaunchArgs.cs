using System;
using System.Globalization;

namespace PaperPushers.Diagnostics
{
    /// <summary>Tiny command-line reader: <c>-flag</c> and <c>-name value</c>.</summary>
    public static class LaunchArgs
    {
        private static string[] _args;
        private static string[] Args => _args ??= Environment.GetCommandLineArgs();

        public static bool Has(string flag)
        {
            foreach (string a in Args)
            {
                if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static string Get(string name)
        {
            string[] args = Args;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }

        public static float GetFloat(string name, float fallback)
        {
            string v = Get(name);
            return v != null && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : fallback;
        }
    }
}
