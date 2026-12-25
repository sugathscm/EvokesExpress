using System.Web.Mvc;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Models;

namespace EvokesExpress.Web.Controllers
{
    public class TrackController : BaseController
    {
        [AllowAnonymous]
        public ActionResult Index(string code)
        {
            var result = string.IsNullOrWhiteSpace(code) ? null : new JobService(Db).Track(code);
            return View(new TrackModel { Code = code, Result = result });
        }
    }
}
