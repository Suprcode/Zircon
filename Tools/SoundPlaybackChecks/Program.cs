using Client;
using Client.Envir;
using Client.Envir.Translations;
using Library;
using NAudio.Wave;
using Shared.Rendering;
using Vortice.DirectSound;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Exercise real DirectSound on Windows without playing game assets.
        ConfigReader.ConfigObjects[typeof(EnglishMessages)] = new EnglishMessages();
        ConfigReader.ConfigObjects[typeof(ChineseMessages)] = new ChineseMessages();
        using var form = new TargetForm { ShowInTaskbar = false };
        CEnvir.Target = form;
        CEnvir.Now = DateTime.Now;
        Config.SoundInBackground = true;
        Config.SoundOverLap = 2;
        Config.SystemVolumeMuted = true;
        DXSoundManager.Create();
        if (DXSoundManager.Error || DXSoundManager.Device == null)
            throw new InvalidOperationException("An active Windows playback device is required.");
        try
        {
            Check(new WaveFormat(22050, 16, 1));
            Check(WaveFormat.CreateIeeeFloatWaveFormat(44100, 2));
        }
        finally { DXSoundManager.Unload(); }
        if (DXSoundManager.Device != null || RenderingPipelineManager.GetRegisteredSoundCaches().Count != 0)
            throw new Exception("Sound resources survived unload.");
    }

    private static void Check(WaveFormat format)
    {
        string path = Path.Combine(Path.GetTempPath(), $"Zircon-{Guid.NewGuid():N}.wav");
        var sound = new DXSound(path, SoundType.System);
        try
        {
            using (var writer = new WaveFileWriter(path, format))
            {
                byte[] silence = new byte[format.AverageBytesPerSecond * 3];
                writer.Write(silence, 0, silence.Length);
            }

            sound.Play();
            sound.Play();
            sound.Play();
            if (sound.BufferList.Count != 2 || sound.BufferList.Any(b => !Playing(b)))
                throw new Exception("Overlap limit or playback failed.");

            Config.SystemVolumeMuted = false;
            Config.SystemVolume = 50;
            sound.SetVolume();
            if (sound.BufferList.Any(b => (int)b.GetVolume() != sound.Volume))
                throw new Exception("Volume did not reach all buffers.");
            Config.SystemVolumeMuted = true;
            sound.SetVolume();
            if (sound.BufferList.Any(b => (int)b.GetVolume() != -10000))
                throw new Exception("Mute failed.");

            sound.Stop();
            if (sound.BufferList.Any(Playing)) throw new Exception("Stop failed.");
            sound.Loop = true;
            sound.Play();
            if (!Playing(sound.BufferList[0]) || sound.ExpireTime != DateTime.MaxValue)
                throw new Exception("Loop failed.");
            Config.SoundInBackground = false;
            sound.UpdateFlags();
            Config.SoundInBackground = true;
            sound.UpdateFlags();
            if (sound.BufferList.Count != 2 || !Playing(sound.BufferList[0]))
                throw new Exception("Background playback update lost loop.");
            sound.Stop();
            if (sound.ExpireTime == DateTime.MaxValue) throw new Exception("Loop never expires.");
            Console.WriteLine($"DirectSound checks passed for {format}");
        }
        finally
        {
            sound.DisposeSoundBuffer();
            File.Delete(path);
        }
    }

    private static bool Playing(IDirectSoundBuffer buffer) =>
        ((BufferStatus)buffer.Status & BufferStatus.Playing) != 0;
}
