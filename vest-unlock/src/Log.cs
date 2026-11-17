using System;
using PhoenixPoint.Modding;

namespace TFTVVestsUnlocked
{
    internal static class Log
    {
        internal static ModLogger Logger;

        internal static void Info(string message)
        {
            try
            {
                if (Logger != null)
                {
                    Logger.LogInfo(message);
                }
            }
            catch
            {
                // Logging must never break mod loading or the equipment screen.
            }
        }

        internal static void Error(string message, Exception ex = null)
        {
            try
            {
                if (Logger != null)
                {
                    Logger.LogError(message, ex);
                }
            }
            catch
            {
                // Logging must never break mod loading or the equipment screen.
            }
        }
    }
}
