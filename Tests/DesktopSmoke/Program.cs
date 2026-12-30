using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Documents;
using System.Windows.Threading;
using KyroBytesLuaTools.Controls;
using KyroBytesLuaTools.Handlers;
using KyroBytesLuaTools.Views;

sealed class FixtureApp : Application { }
static class Program
{
    static int assertions;
    static readonly List<(string Title, string Message, bool Error)> Notifications = new();
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var app = new FixtureApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
            app.Resources.MergedDictionaries.Add(new MaterialDesignThemes.Wpf.BundledTheme
            { BaseTheme = MaterialDesignThemes.Wpf.BaseTheme.Dark, PrimaryColor = MaterialDesignColors.PrimaryColor.Teal, SecondaryColor = MaterialDesignColors.SecondaryColor.Cyan });
            foreach (string resource in new[]
            { "pack://application:,,,/MaterialDesignThemes.Wpf;component/Themes/MaterialDesign3.Defaults.xaml",
              "pack://application:,,,/XteamLuaTools;component/Styles/DarkTheme.xaml",
              "pack://application:,,,/XteamLuaTools;component/Styles/Animations.xaml",
              "pack://application:,,,/XteamLuaTools;component/Styles/EnhancedAnimations.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(resource) });
            typeof(WindowsNotifications).GetProperty("TestSink", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null,
                (Action<string,string,bool>)((title,message,error) => Notifications.Add((title,message,error))));
            MotionPreferences.Current.Enabled = false;
            string fixtures = Path.Combine(Path.GetTempPath(), "KyroBytes-desktop-smoke-" + Guid.NewGuid().ToString("N"), "ملفات عربية");
            Directory.CreateDirectory(fixtures);
            string source = Path.Combine(fixtures, "smoke.lua");
            File.WriteAllText(source, "local nums = {2,3,5}\nlocal function total(list) local n=0 for _,v in ipairs(list) do n=n+v end return n end\nprint('total=' .. total(nums))\n", new UTF8Encoding(true));
            string invalidSource = Path.Combine(fixtures, "invalid.lua");
            File.WriteAllText(invalidSource, "local function = ???");
            string invalidChunk = Path.Combine(fixtures, "invalid.luac");
            File.WriteAllText(invalidChunk, "this is not Lua bytecode");

            var main = new MainWindow();
            var mainRoot = (FrameworkElement)main.Content;
            TextElement.SetFontFamily(mainRoot, main.FontFamily);
            TextElement.SetFontSize(mainRoot, main.FontSize);
            TextElement.SetForeground(mainRoot, main.Foreground);
            main.Content = null;
            using var host = new HwndSource(new HwndSourceParameters("KyroBytes offscreen regression")
            { Width = 1240, Height = 800, PositionX = -15000, PositionY = -15000, WindowStyle = unchecked((int)0x80000000) });
            host.RootVisual = mainRoot;
            Pump(80);
            var compiler = (CompilerControl)((Border)main.FindName("CompilerSection")).Child;
            var decompiler = (DecompilerControl)((Border)main.FindName("DecompilerSection")).Child;
            Layout(mainRoot, new Size(1240,800));
            Check(Find<ToggleButton>(compiler, "ValidateOnlyToggle").IsChecked == false, "syntax-only defaults off");
            Check(Find<ToggleButton>(compiler, "DebugToggle").IsChecked == true, "debug information defaults on");
            if (args.Contains("--layout-only"))
            {
                var bitmap = new RenderTargetBitmap(1240,800,96,96,PixelFormats.Pbgra32);
                bitmap.Render(mainRoot);
                var encoder = new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                string image = Path.Combine(fixtures,"compiler-layout.png");
                using(var output=File.Create(image)) encoder.Save(output);
                Console.WriteLine(image);
                foreach(var title in Children(compiler).OfType<TextBlock>().Where(t=>t.Text is "Build settings" or "Activity" or "Source files"))
                    Console.WriteLine($"Title {title.Text} at {title.TransformToAncestor(mainRoot).Transform(new Point())}; size {title.ActualWidth}x{title.ActualHeight}; clip={title.Clip}; layoutClip={LayoutInformation.GetLayoutClip(title)}");
                foreach(var toggle in new[]{Find<ToggleButton>(compiler,"ValidateOnlyToggle"),Find<ToggleButton>(compiler,"DebugToggle")})
                    Console.WriteLine($"Toggle {toggle.Name} checked={toggle.IsChecked} dims={toggle.ActualWidth}x{toggle.ActualHeight} template={toggle.Template}");
                host.RootVisual=null;main.Close();app.Shutdown();return 0;
            }
            Check(compiler.IsLoaded, "compiler control is actually loaded");
            Click(compiler, "CompileButton");
            Check(Text(compiler, "StatusText") == "Select source files", "compiler empty selection feedback");
            Select(compiler, new[] { source });
            Check(Text(compiler, "SelectionCountText") == "1 file", "compiler selection updates UI");
            Find<ComboBox>(compiler, "TargetVersionCombo").SelectedIndex = 3;
            Find<ToggleButton>(compiler, "DebugToggle").IsChecked = true;
            Click(compiler, "CompileButton");
            Check(Field<bool>(compiler, "isProcessing") && !Find<Button>(compiler, "CompileButton").IsEnabled, "compile disables while actual job starts");
            Check(Find<Button>(compiler, "CancelCompileButton").Visibility == Visibility.Visible, "compile exposes cancel while running");
            WaitUntil(() => !Field<bool>(compiler, "isProcessing"), 15000);
            Check(Text(compiler, "BuildSummaryText") == "1 compiled · 0 failed", "compile result comes from actual batch");
            CheckStatusColor(compiler, "SuccessColor", "compiler success color");
            Check(Find<Button>(compiler, "CompileButton").IsEnabled && Find<Button>(compiler, "CancelCompileButton").Visibility == Visibility.Collapsed, "compile restores controls");
            string outputDirectory = Field<string>(compiler, "lastOutputDirectory");
            string chunk = Directory.GetFiles(outputDirectory, "*.luac").Single();
            byte[] chunkBytes = File.ReadAllBytes(chunk);
            Check(chunkBytes[0] == 0x1B && chunkBytes[4] == 0x54, "compiler button writes real selected bytecode");
            Check(Notifications.Any(n => n.Title == "Compilation complete" && !n.Error), "compile success routes notification");

            Select(compiler, new[] { source, invalidSource });
            Click(compiler, "CompileButton");
            WaitUntil(() => !Field<bool>(compiler, "isProcessing"), 15000);
            Check(Text(compiler, "BuildSummaryText") == "1 compiled · 1 failed", "compiler partial failure counts are truthful");
            Check(Text(compiler, "StatusText") == "Completed with errors", "compiler partial failure status");
            CheckStatusColor(compiler, "WarningColor", "compiler partial failure color");
            Check(Find<FrameworkElement>(compiler, "LogPanel").Visibility == Visibility.Visible, "compiler error opens log");
            Check(Notifications.Any(n => n.Title == "Compilation finished with errors" && n.Error), "compiler partial failure routes error notification");

            Select(compiler, new[] { source });
            Find<ToggleButton>(compiler, "ValidateOnlyToggle").IsChecked = true;
            Click(compiler, "CompileButton");
            WaitUntil(() => !Field<bool>(compiler, "isProcessing"), 15000);
            Check(Text(compiler, "BuildSummaryText") == "1 validated · 0 failed", "compiler syntax-only result");
            Check(!Directory.GetFiles(Field<string>(compiler, "lastOutputDirectory")).Any(), "syntax only writes no fake bytecode");
            Find<ToggleButton>(compiler, "ValidateOnlyToggle").IsChecked = false;
            Select(compiler, new[] { source });
            Click(compiler, "CompileButton");
            Click(compiler, "CancelCompileButton");
            WaitUntil(() => !Field<bool>(compiler, "isProcessing"), 15000);
            Check(Text(compiler, "BuildSummaryText").StartsWith("Cancelled"), "cancel button cancels actual compiler");
            CheckStatusColor(compiler, "WarningColor", "compiler cancel color");
            Check(Find<Button>(compiler, "CompileButton").IsEnabled, "cancel restores primary action");

            if (!args.Contains("--compiler-only"))
            {
                ShowSection(main, "DecompilerSection");
                Layout(mainRoot,new Size(1240,800));
                Select(decompiler, new[] { chunk });
                Check(Find<Button>(decompiler, "DecompileButton").IsEnabled, "decompiler selection enables action");
                Click(decompiler, "DecompileButton");
                Check(Field<bool>(decompiler, "isBusy"), "decompile starts actual job");
                WaitUntil(() => !Field<bool>(decompiler, "isBusy"), 30000);
                Check(Text(decompiler, "StatusText") == "Complete", "decompile completes source recovery: " + Find<TextBox>(decompiler, "DecompilerConsoleOutput").Text);
                CheckStatusColor(decompiler, "SuccessColor", "decompiler success color");
                string recovered = Directory.GetFiles(Field<string>(decompiler, "lastOutputDirectory"), "*.lua").Single();
                Check(File.ReadAllText(recovered).Contains("print"), "decompiler button saves actual source");
                Check(RunFixture(recovered).Trim() == "total=10", "recovered fixture executes with same behavior");
                Select(decompiler,new[] { chunk,invalidChunk });
                Click(decompiler, "DecompileButton");
                WaitUntil(() => !Field<bool>(decompiler, "isBusy"),30000);
                Check(Text(decompiler, "StatusText") == "Finished with issues", "decompile partial failure truthful status");
                CheckStatusColor(decompiler, "WarningColor", "decompiler partial failure color");
                Check(Text(decompiler, "WorkflowResultText").StartsWith("1 outputs saved · 1 failed"), "decompile typed partial counts");
                Check(Find<Expander>(decompiler, "SessionLogExpander").IsExpanded, "decompile error opens log");
                Check(Notifications.Any(n => n.Title == "Decompilation finished with issues" && n.Error), "decompile partial failure routes notification");
                Select(decompiler,new[] { chunk });
                Click(decompiler, "DecompileButton");
                Click(decompiler, "CancelDecompileButton");
                WaitUntil(() => !Field<bool>(decompiler, "isBusy"),30000);
                Check(Text(decompiler, "StatusText") == "Cancelled" && Find<Button>(decompiler, "DecompileButton").IsEnabled, "decompiler cancellation restores UI");
                CheckStatusColor(decompiler, "WarningColor", "decompiler cancel color");
            }
            foreach (Size size in new[] { new Size(1240,800),new Size(1020,680) })
                foreach (string sectionName in new[] { "CompilerSection","DecompilerSection","DiscordSection" })
                {
                    ShowSection(main,sectionName);
                    Layout(mainRoot,size);
                    var section = (Border)main.FindName(sectionName);
                    var buttons = Children(section).OfType<Button>().Where(b => b.IsVisible && b.ActualWidth > 0).ToList();
                    Check(buttons.Count >= 2,sectionName + " nonempty button layout");
                    foreach (Button button in buttons)
                    {
                        Point position = button.TransformToAncestor(mainRoot).Transform(new Point());
                        Check(position.X >= 207 && position.X+button.ActualWidth <= size.Width+1,button.Name+" horizontal viewport "+size.Width);
                        if (button.Content is ActionButtonContent content)
                            Check(content.DesiredSize.Width <= button.ActualWidth+1,button.Name+" action content fits "+size.Width);
                        if (button.Name is "CompileButton" or "DecompileButton")
                            Check(position.Y >= 0 && position.Y + button.ActualHeight <= size.Height + 1,button.Name+" primary action reachable without scrolling "+size.Width);
                    }
                }
            Console.WriteLine($"PASS {assertions} desktop smoke assertions. Actual WPF buttons exercised; no clipboard, dialogs, browser or Windows notification registration. Fixture: {fixtures}");
            host.RootVisual = null;
            main.Close();
            app.Shutdown();
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static string RunFixture(string path)
    {
        string name = "test-"+Guid.NewGuid().ToString("N")+".lua";
        string temporary = Path.Combine(Path.GetDirectoryName(path)!,name);
        File.Copy(path,temporary);
        var start = new ProcessStartInfo(ToolPaths.FindTool(Path.Combine("lua54","lua.exe"))!)
        { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(path)! };
        start.ArgumentList.Add(name);
        using var process = Process.Start(start)!;
        string output=process.StandardOutput.ReadToEnd();
        string error=process.StandardError.ReadToEnd();
        process.WaitForExit();
        File.Delete(temporary);
        Check(process.ExitCode==0,"recovered fixture runtime returns zero: "+error);
        return output;
    }
    static void Select(object control,IEnumerable<string> paths) => control.GetType().GetMethod("SetSelection",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(control,new object[] { paths });
    static T Field<T>(object control,string name) => (T)control.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(control)!;
    static T Find<T>(FrameworkElement control,string name) where T:FrameworkElement => (T)control.FindName(name);
    static string Text(FrameworkElement control,string name) => Find<TextBlock>(control,name).Text;
    static void CheckStatusColor(FrameworkElement control,string resourceName,string description) => Check(
        ((SolidColorBrush)Find<System.Windows.Shapes.Ellipse>(control,"StatusDot").Fill).Color == ((SolidColorBrush)control.FindResource(resourceName)).Color,description);
    static void Click(FrameworkElement control,string name) => Find<Button>(control,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    static void Layout(FrameworkElement root,Size size) { root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();Pump(20); }
    static void ShowSection(MainWindow main,string name)
    {
        foreach (string section in new[] { "CompilerSection","DecompilerSection","DiscordSection" })
            ((Border)main.FindName(section)).Visibility=section==name?Visibility.Visible:Visibility.Collapsed;
    }
    static void WaitUntil(Func<bool> complete,int timeout)
    {
        var watch=Stopwatch.StartNew();
        do { Pump(25);if(watch.ElapsedMilliseconds>timeout)throw new TimeoutException("WPF job did not settle."); } while(!complete());
        Pump(50);
    }
    static void Pump(int milliseconds)
    {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick+=(_,_)=> { timer.Stop();frame.Continue=false; };timer.Start();Dispatcher.PushFrame(frame);
    }
    static void Check(bool condition,string name) { if(!condition)throw new Exception("FAIL: "+name);assertions++; }
    static IEnumerable<DependencyObject> Children(DependencyObject root)
    {
        for(int index=0;index<VisualTreeHelper.GetChildrenCount(root);index++)
        { var child=VisualTreeHelper.GetChild(root,index);yield return child;foreach(var descendant in Children(child))yield return descendant; }
    }
}
