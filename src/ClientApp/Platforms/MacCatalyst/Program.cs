using UIKit;

namespace eShop.ClientApp;

public class Program
{
    // This is the main entry point of the application.
    static void Main(string[] args)
    {
        // Unhandled managed exceptions lose their original stack trace when they cross into Objective-C,
        // so log them before that happens.
        ObjCRuntime.Runtime.MarshalManagedException += (_, e) => Console.Error.WriteLine($"Unhandled managed exception: {e.Exception}");

        // if you want to use a different Application Delegate class from "AppDelegate"
        // you can specify it here.
        UIApplication.Main(args, null, typeof(AppDelegate));
    }
}
