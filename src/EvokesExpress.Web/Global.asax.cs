using System;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using EvokesExpress.Web.Infrastructure;

namespace EvokesExpress.Web
{
    public class MvcApplication : HttpApplication
    {
        protected void Application_Start()
        {
            MvcHandler.DisableMvcResponseHeader = true;
            GlobalFilters.Filters.Add(new HttpsUnlessLocalAttribute());
            RouteConfig.RegisterRoutes(RouteTable.Routes);
        }

        protected void Application_Error(object sender, EventArgs e)
        {
            var error = Server.GetLastError();
            var http = error as HttpException;
            if (http != null && http.GetHttpCode() == 404) { return; }
            ErrorLog.Write(error, Server.MapPath("~/App_Data"));
        }
    }
}
