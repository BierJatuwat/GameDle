using IdleRpg.Web;

var app = WebSite.Build(args, null, out var error);
if (app is null)
{
    Console.Error.WriteLine(error);
    return 1;
}

app.Run();
return 0;
