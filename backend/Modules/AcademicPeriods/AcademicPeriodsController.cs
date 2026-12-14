using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.AcademicPeriods;

[ApiController]
[Authorize(Roles = "Admin,Reviewer,User")]
[Route("api/academic-periods")]
public sealed class AcademicPeriodsController(AcademicPeriodService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AcademicPeriodItem>>> List(CancellationToken cancellationToken) =>
        Ok(await service.ListAsync(cancellationToken));
}
