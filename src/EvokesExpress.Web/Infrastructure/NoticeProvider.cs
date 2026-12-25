using System;
using System.Collections.Generic;
using System.Web;
using System.Web.Mvc;

namespace EvokesExpress.Web.Infrastructure
{
    /// <summary>Carries one short message to the next page in a cookie, because the site keeps no sessions.</summary>
    public class NoticeProvider : ITempDataProvider
    {
        private const string Name = "Notice";

        public IDictionary<string, object> LoadTempData(ControllerContext context)
        {
            var values = new Dictionary<string, object>();
            var cookie = context.HttpContext.Request.Cookies[Name];
            if (cookie == null || string.IsNullOrEmpty(cookie.Value)) { return values; }
            values[Name] = HttpUtility.UrlDecode(cookie.Value);
            Send(context, "", DateTime.UtcNow.AddYears(-1));
            return values;
        }

        public void SaveTempData(ControllerContext context, IDictionary<string, object> values)
        {
            object text;
            if (values != null && values.TryGetValue(Name, out text)) { Send(context, HttpUtility.UrlEncode(Convert.ToString(text)), DateTime.MinValue); }
        }

        private static void Send(ControllerContext context, string value, DateTime expires)
        {
            var cookie = new HttpCookie(Name, value) { HttpOnly = true, Secure = !context.HttpContext.Request.IsLocal, SameSite = SameSiteMode.Lax };
            if (expires != DateTime.MinValue) { cookie.Expires = expires; }
            context.HttpContext.Response.Cookies.Set(cookie);
        }
    }
}
