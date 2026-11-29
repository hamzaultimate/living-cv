using Portfolio.Web.Services;

namespace Portfolio.Web.Pages.Admin;

/// <summary>
/// The owner's CV check: how the CV that <c>/cv</c> and the PDF show right now scores on the ATS rules, computed from the database on every visit. Read-only:
/// no form, no write, nothing stored, so it cannot collide with an editor's stamp. Only the signed-in owner can open it (the whole /Admin folder is authorised).
/// </summary>
public class CvCheckModel : AdminPageModel
{
    private readonly CvCheckService _check;

    public CvCheckModel(CvCheckService check) => _check = check;

    public CvCheckResult Result { get; private set; } = null!;

    public async Task OnGetAsync() => Result = await _check.CheckAsync();

    public static string Word(CvCheckStatus status) => status switch
    {
        CvCheckStatus.Pass => "Pass",
        CvCheckStatus.Fail => "Fix",
        _ => "Not applicable",
    };
}
