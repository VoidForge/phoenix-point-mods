using System;
using PhoenixPoint.Modding;

namespace BetterMissionaryCenter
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
                // Logging must never break the daily haven update.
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
                // Logging must never break the daily haven update.
            }
        }
    }
}
