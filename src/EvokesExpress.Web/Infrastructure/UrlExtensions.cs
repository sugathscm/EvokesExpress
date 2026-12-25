using System.IO;
using System.Web.Mvc;

namespace EvokesExpress.Web.Infrastructure
{
    public static class UrlExtensions
    {
        /// <summary>A file under Content. The address changes with the file, so browsers never keep an old copy.</summary>
        public static string Asset(this UrlHelper url, string name)
        {
            var path = "~/Content/" + name;
            var changed = File.GetLastWriteTimeUtc(url.RequestContext.HttpContext.Server.MapPath(path));
            return url.Content(path) + "?v=" + changed.Ticks.ToString("x");
        }
    }
}
