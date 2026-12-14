using Android.App;
using Android.Content.PM;
using Android.OS;

namespace Vending.Mobile;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        // Запрос разрешений на камеру и микрофон (фото/видео и голосовой ввод)
        RequestPermissions(new[]
        {
            Android.Manifest.Permission.Camera,
            Android.Manifest.Permission.RecordAudio,
            Android.Manifest.Permission.ReadMediaImages,
            Android.Manifest.Permission.ReadMediaVideo
        }, 1000);
    }
}
