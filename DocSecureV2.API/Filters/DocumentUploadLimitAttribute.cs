using DocSecureV2.Application.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace DocSecureV2.API.Filters;

// Reject known oversized requests before MVC attempts multipart model binding.
[AttributeUsage(AttributeTargets.Method)]
public sealed class DocumentUploadLimitAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (context.HttpContext.Request.ContentLength > DocumentUploadLimits.MaxRequestBytes)
            context.Result = new ObjectResult("Mỗi tệp được tối đa 4 MB.") { StatusCode = 413 };
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
