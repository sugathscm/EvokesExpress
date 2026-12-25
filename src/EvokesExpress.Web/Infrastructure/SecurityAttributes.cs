using System;
using System.Web.Mvc;
using EvokesExpress.Core.Services;

namespace EvokesExpress.Web.Infrastructure
{
    /// <summary>The permission an action needs. BaseController enforces it.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class NeedsAttribute : Attribute
    {
        public NeedsAttribute(Permission permission) { Permission = permission; }
        public Permission Permission { get; private set; }
    }

    /// <summary>Sends visitors to https, except on a developer's own computer.</summary>
    public sealed class HttpsUnlessLocalAttribute : RequireHttpsAttribute
    {
        public override void OnAuthorization(AuthorizationContext filterContext)
        {
            if (!filterContext.HttpContext.Request.IsLocal) { base.OnAuthorization(filterContext); }
        }
    }
}
