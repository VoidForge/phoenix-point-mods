using System;
using System.Reflection;

namespace MultiTeamMissions
{
    /// <summary>
    /// Finds types in TFTV without referencing TFTV.dll at compile time.
    /// TFTV may be loaded after this mod, so callers retry instead of caching a
    /// failure.
    /// </summary>
    internal static class TftvReflection
    {
        internal static bool IsLoaded()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    if (assembly.GetName().Name == "TFTV")
                    {
                        return true;
                    }
                }
                catch
                {
                    continue;
                }
            }

            return false;
        }

        internal static Type FindType(string fullName)
        {
            Type type = Type.GetType(fullName + ", TFTV", false);
            if (type != null)
            {
                return type;
            }

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    type = assembly.GetType(fullName, false);
                }
                catch
                {
                    continue;
                }

                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }
    }
}
