using System.Net;

namespace EksarElmalal.Integration.Tests;

[Collection(GameAppCollection.Name)]
public class WebTests(GameApp app)
{
    [Fact]
    public async Task Home_page_is_right_to_left_egyptian_arabic()
    {
        var html = await app.CreateClient().GetStringAsync("/");
        Assert.Contains("<html lang=\"ar-EG\" dir=\"rtl\">", html);
        Assert.Contains("<title>اكسر الملل</title>", html);
    }

    [Fact]
    public async Task Health_check_reaches_the_database() =>
        Assert.Equal("Healthy", await app.CreateClient().GetStringAsync("/health"));

    [Fact]
    public async Task There_is_no_catch_all_id_route() =>
        Assert.Equal(HttpStatusCode.NotFound, (await app.CreateClient().GetAsync("/home/index/1")).StatusCode);
}
