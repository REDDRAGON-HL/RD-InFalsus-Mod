using System;
using System.IO;

namespace CustomSong
{
    internal static class AnomalyClip
    {
        private static string _name;

        internal static string Register(string video)
        {
            try
            {
                string wav = Extract(video);
                if (wav == null) return null;
                string name = "anomaly" + Math.Abs(video.GetHashCode()).ToString("X8");
                if (!AudioCatalog.Add(name, wav, -1, out string reason))
                {
                    ModLog.Warn($"anomaly: the animation's sound could not be registered: {reason}");
                    return null;
                }

                _name = name + ".wav";
                AnomalySound.MutePreview();
                return _name;
            }
            catch (Exception e)
            {
                ModLog.Warn("anomaly: the animation's sound could not be prepared: " + ModLog.Describe(e));
                return null;
            }
        }

        private static string Extract(string video)
        {
            string wav = Path.Combine(Path.GetTempPath(), "customsong_" +
                                      Math.Abs(video.GetHashCode()).ToString("X8") + ".wav");

            try
            {
                if (File.Exists(wav) && new FileInfo(wav).Length > 44) return wav;
            }
            catch (Exception)
            {
            }

            int length = Mp3Decoder.Measure(video, out string reason);
            if (length <= 0)
            {
                return null;
            }

            byte[] bytes = Mp3Decoder.Decode(video, out reason);
            if (bytes == null)
            {
                ModLog.Warn($"anomaly: the animation's sound could not be decoded: {reason}");
                return null;
            }

            File.WriteAllBytes(wav, bytes);
            return wav;
        }
    }
}
