using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Characters;

namespace MapleDock.App.Qa;

/// <summary>묶은 앱을 스스로 눌러 보고 화면을 그림으로 남긴다. QA 용으로 묶을 때만(<c>-p:Qa=true</c>) 들어간다.</summary>
/// <remarks>
/// 자료 폴더의 `cmd` 에 적힌 명령을 차례로 하고 결과를 `out` 에 적는다. 명령은 `scripts/qa.sh` 로 보낸다.
/// 그림에는 실제 캐릭터가 나오므로 리포에 넣지 않는다.
/// </remarks>
[SupportedOSPlatform("macos")]
internal static class QaDriver
{
    [DllImport("MapleDockWeb", EntryPoint = "qa_click")]
    private static extern int Click(double x, double y);

    [DllImport("MapleDockWeb", EntryPoint = "qa_web_shot")]
    private static extern void WebShot([MarshalAs(UnmanagedType.LPUTF8Str)] string path);

    private static string Folder => AppServices.Folder;

    public static void Start(MainWindow window)
    {
        var command = Path.Combine(Folder, "cmd");
        var busy = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += async (_, _) =>
        {
            if (busy || !File.Exists(command)) return;
            busy = true;
            var lines = File.ReadAllLines(command);
            File.Delete(command);
            var output = new List<string>();
            foreach (var line in lines.Where(line => line.Trim().Length > 0))
            {
                try { output.Add($"{line} => {await Run(window, line.Trim())}"); }
                catch (Exception error) { output.Add($"{line} => ERROR {error.GetType().Name} {error.Message}"); }
            }
            File.WriteAllLines(Path.Combine(Folder, "out.tmp"), output);
            File.Move(Path.Combine(Folder, "out.tmp"), Path.Combine(Folder, "out"), true);
            busy = false;
        };
        timer.Start();
    }

    private static async Task<string> Run(MainWindow window, string line)
    {
        var space = line.IndexOf(' ');
        var (verb, rest) = space < 0 ? (line, "") : (line[..space], line[(space + 1)..]);
        var main = (MainModel)window.DataContext!;
        switch (verb)
        {
            case "shot":
                using (var bitmap = new RenderTargetBitmap(new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height)))
                {
                    bitmap.Render(window);
                    using var file = File.Create(Path.Combine(Folder, rest + ".png"));
#pragma warning disable CS0618
                    bitmap.Save(file);
#pragma warning restore CS0618
                }
                return "ok";
            // 지금 보이는 글. 그림을 보지 않고 값을 확인할 때 쓴다.
            case "texts":
                return string.Join(" | ", window.GetVisualDescendants().OfType<TextBlock>()
                    .Where(text => text.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(text.Text)).Select(text => text.Text));
            case "webshot":
                WebShot(Path.Combine(Folder, rest + ".png"));
                await Task.Delay(1500);
                return File.Exists(Path.Combine(Folder, rest + ".png")) ? "ok" : "no file";
            case "sleep":
                await Task.Delay(int.Parse(rest));
                return "ok";
            // 받는 일이 끝날 때까지 기다린다.
            case "idle":
                for (var i = 0; i < 300; i++)
                {
                    if (!main.Library.IsLoading && (main.Detail as CharacterModel)?.IsRefreshing != true) break;
                    await Task.Delay(100);
                }
                await Task.Delay(700);
                return (main.Detail as CharacterModel)?.IsRefreshing == true ? "still busy" : "ok";
            case "size":
                var parts = rest.Split(' ');
                (window.Width, window.Height) = (double.Parse(parts[0]), double.Parse(parts[1]));
                await Task.Delay(400);
                return window.ClientSize.ToString();
            case "scroll":
                var viewer = window.GetVisualDescendants().OfType<ScrollViewer>()
                    .Where(v => v.IsEffectivelyVisible && v.Extent.Height > v.Viewport.Height + 1 && v.TranslatePoint(default, window)?.X > 200)
                    .OrderByDescending(v => v.Bounds.Width * v.Bounds.Height).FirstOrDefault();
                if (viewer is null) return "nothing to scroll";
                viewer.Offset = new Vector(0, double.Parse(rest));
                await Task.Delay(300);
                return $"{viewer.Offset.Y} of {viewer.Extent.Height - viewer.Viewport.Height}";
            case "names":
                return string.Join(" | ", Targets(window).Select(NameOf).Where(name => name.Length > 0));
            // 캐릭터의 번호. 이름은 적지 않는다.
            case "jobs":
                return string.Join(" | ", main.Library.Characters.Select((c, i) => $"{i}:{c.Job}/{c.Level}"));
            case "pick":
                main.PickCharacterCommand.Execute(main.Library.Characters[int.Parse(rest)].Ocid);
                return "ok";
            case "click":
                var target = Targets(window).FirstOrDefault(control => NameOf(control) == rest)
                    ?? Targets(window).FirstOrDefault(control => NameOf(control).StartsWith(rest, StringComparison.Ordinal));
                if (target is null) return "NOT FOUND";
                target.BringIntoView();
                await Task.Delay(150);
                var center = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
                var hit = window.InputHitTest(center) as Visual;
                var reaches = hit is not null && (hit == target || target.IsVisualAncestorOf(hit));
                var sent = Click(center.X, center.Y);
                await Task.Delay(400);
                return $"enabled={target.IsEffectivelyEnabled} hit={(reaches ? "target" : hit?.GetType().Name ?? "none")} native={sent}";
            case "quit":
                Dispatcher.UIThread.Post(window.Close, DispatcherPriority.Background);
                return "ok";
            default:
                return "unknown";
        }
    }

    private static IEnumerable<Control> Targets(Window window) => window.GetVisualDescendants().OfType<Control>()
        .Where(control => control is Button or ListBoxItem && control.IsEffectivelyVisible);

    private static string NameOf(Control control) =>
        AutomationProperties.GetName(control) is { Length: > 0 } name ? name
        : control is ContentControl { Content: string text } ? text
        : string.Join(" ", control.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
}
