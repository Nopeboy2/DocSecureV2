using Microsoft.AspNetCore.Mvc;

namespace DocSecureV2.API.Controllers
{
    public class DocumentFoldersController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
