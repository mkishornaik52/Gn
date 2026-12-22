using Android.App;
using Android.Content;
using Android.Media;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Widget;
using YoutubeExplode;
using YoutubeExplode.Videos.Streams;

namespace YtSaver;

[Activity(Label = "YT Saver", MainLauncher = true, Exported = true, LaunchMode = Android.Content.PM.LaunchMode.SingleTop)]
[IntentFilter(new[] { Intent.ActionSend }, Categories = new[] { Intent.CategoryDefault }, DataMimeType = "text/plain")]
public class MainActivity : Activity
{
    EditText link; Spinner quality; Button go; TextView status;

    protected override void OnCreate(Bundle state)
    {
        base.OnCreate(state);
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetPadding(48, 96, 48, 48);
        link = new EditText(this) { Hint = "Paste YouTube link" };
        quality = new Spinner(this);
        quality.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerDropDownItem,
            new[] { "1080p", "720p", "480p", "Audio only" });
        go = new Button(this) { Text = "Download" };
        status = new TextView(this);
        foreach (var v in new View[] { link, quality, go, status }) root.AddView(v);
        SetContentView(root);
        go.Click += async (_, _) => await Download();
        ReadShare(Intent);
    }

    protected override void OnNewIntent(Intent intent) { base.OnNewIntent(intent); ReadShare(intent); }

    void ReadShare(Intent i)
    {
        var text = i?.GetStringExtra(Intent.ExtraText);
        if (text != null) link.Text = text;
    }

    async Task Download()
    {
        go.Enabled = false;
        Window.AddFlags(WindowManagerFlags.KeepScreenOn);
        var dir = CacheDir.AbsolutePath;
        string v = System.IO.Path.Combine(dir, "v.mp4"), a = System.IO.Path.Combine(dir, "a.m4a"),
               o = System.IO.Path.Combine(dir, "o.mp4");
        try
        {
            var url = link.Text.Trim();
            var height = quality.SelectedItemPosition switch { 0 => 1080, 1 => 720, 2 => 480, _ => 0 };
            var progress = new Progress<double>(p => status.Text = $"Downloading {p:P0}");
            status.Text = "Reading video...";
            var yt = new YoutubeClient();
            var (title, manifest) = await Task.Run(async () =>
            {
                var info = await yt.Videos.GetAsync(url);
                return (info.Title, await yt.Videos.Streams.GetManifestAsync(info.Id));
            });
            var name = string.Concat(title.Split(System.IO.Path.GetInvalidFileNameChars()));
            if (name.Length > 80) name = name[..80];
            var audio = manifest.GetAudioOnlyStreams().Where(s => s.Container == Container.Mp4)
                .OrderByDescending(s => s.Bitrate.BitsPerSecond).First();
            await Task.Run(async () => await yt.Videos.Streams.DownloadAsync(audio, a, progress));
            if (height == 0) Save(a, name + ".m4a", "audio/mp4");
            else
            {
                var video = manifest.GetVideoOnlyStreams()
                    .Where(s => s.Container == Container.Mp4 && s.VideoCodec.StartsWith("avc1")
                        && Math.Min(s.VideoResolution.Width, s.VideoResolution.Height) <= height)
                    .OrderByDescending(s => s.VideoResolution.Area).ThenByDescending(s => s.Bitrate.BitsPerSecond).First();
                await Task.Run(async () => await yt.Videos.Streams.DownloadAsync(video, v, progress));
                status.Text = "Merging...";
                await Task.Run(() => Merge(v, a, o));
                Save(o, name + ".mp4", "video/mp4");
            }
            status.Text = "Saved to Downloads";
        }
        catch (Exception e) { status.Text = "Failed: " + e.Message; }
        finally
        {
            foreach (var f in new[] { v, a, o }) System.IO.File.Delete(f);
            Window.ClearFlags(WindowManagerFlags.KeepScreenOn);
            go.Enabled = true;
        }
    }

    static void Merge(string video, string audio, string output)
    {
        using var muxer = new MediaMuxer(output, MuxerOutputType.Mpeg4);
        var inputs = new[] { video, audio }.Select(path =>
        {
            var ex = new MediaExtractor();
            ex.SetDataSource(path);
            ex.SelectTrack(0);
            return (ex, track: muxer.AddTrack(ex.GetTrackFormat(0)));
        }).ToList();
        muxer.Start();
        var buffer = Java.Nio.ByteBuffer.Allocate(8 * 1024 * 1024);
        var info = new MediaCodec.BufferInfo();
        foreach (var (ex, track) in inputs)
        {
            int size;
            while ((size = ex.ReadSampleData(buffer, 0)) >= 0)
            {
                var flags = (ex.SampleFlags & MediaExtractorSampleFlags.Sync) != 0
                    ? MediaCodecBufferFlags.KeyFrame : MediaCodecBufferFlags.None;
                info.Set(0, size, ex.SampleTime, flags);
                muxer.WriteSampleData(track, buffer, info);
                ex.Advance();
            }
            ex.Release();
        }
        muxer.Stop();
    }

    void Save(string path, string name, string mime)
    {
        var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, name);
        values.Put(MediaStore.IMediaColumns.MimeType, mime);
        values.Put(MediaStore.IMediaColumns.RelativePath, Android.OS.Environment.DirectoryDownloads);
        var uri = ContentResolver.Insert(MediaStore.Downloads.ExternalContentUri, values);
        using var output = ContentResolver.OpenOutputStream(uri);
        using var input = System.IO.File.OpenRead(path);
        input.CopyTo(output);
    }
}
