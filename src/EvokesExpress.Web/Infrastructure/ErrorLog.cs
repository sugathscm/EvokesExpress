using System;
using System.IO;

namespace EvokesExpress.Web.Infrastructure
{
    /// <summary>Writes to App_Data, which IIS never serves to browsers.</summary>
    public static class ErrorLog
    {
        private static readonly object Gate = new object();

        public static void Write(Exception error, string folder)
        {
            try
            {
                var file = Path.Combine(folder, "errors-" + DateTime.UtcNow.ToString("yyyy-MM-dd") + ".log");
                lock (Gate) { File.AppendAllText(file, DateTime.UtcNow.ToString("u") + " " + error + Environment.NewLine + Environment.NewLine); }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
