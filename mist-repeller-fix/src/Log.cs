using System;
using PhoenixPoint.Modding;

namespace MistRepellerFix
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
            }
        }
    }
}
