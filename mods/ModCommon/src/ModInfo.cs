using System.Reflection;

namespace ModCommon
{
    // Reads the version the build stamped into a mod's assembly (from mods/<Mod>/mod.json, see mods/Directory.Build.targets).
    public static class ModInfo
    {
        // Plain "X.Y.Z" (build metadata after '+' removed). This is what goes to KitchenLib's BaseMod.
        public static string Version(Assembly assembly)
        {
            string full = BuildVersion(assembly);
            int plus = full.IndexOf('+');
            return plus < 0 ? full : full.Substring(0, plus);
        }

        // The full informational version: "X.Y.Z" for a release build, "X.Y.Z+dev.<commit>[.dirty]" otherwise.
        public static string BuildVersion(Assembly assembly)
        {
            var attribute = (AssemblyInformationalVersionAttribute)System.Attribute.GetCustomAttribute(assembly, typeof(AssemblyInformationalVersionAttribute));
            if (attribute != null && !string.IsNullOrEmpty(attribute.InformationalVersion))
            {
                return attribute.InformationalVersion;
            }
            System.Version v = assembly.GetName().Version;
            return v == null ? "0.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }
}
