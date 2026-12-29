using IdleRpg.Web;

// --check loads the game and leaves, so that an update can tell whether new data can be read before using it.
if (args.Contains("--check"))
{
    try
    {
        if (WebSite.Build(args.Where(a => a != "--check").ToArray(), null, out var why) is null)
        {
            Console.Error.WriteLine(why);
            return 1;
        }
    }
    catch (Exception e)
    {
        Console.Error.WriteLine("โหลดข้อมูลเกมไม่ได้: " + e.Message);
        return 1;
    }

    Console.WriteLine("โหลดข้อมูลเกมได้");
    return 0;
}

var app = WebSite.Build(args, null, out var error);
if (app is null)
{
    Console.Error.WriteLine(error);
    return 1;
}

app.Run();
return 0;
