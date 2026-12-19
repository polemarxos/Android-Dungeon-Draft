using UnityEditor;
using UnityEngine;

namespace DungeonDraft.EditorTools
{
    /// <summary>
    /// Import settings for Resources/Audio: short effects are mono ADPCM decoded at load (cheap to play),
    /// the music loops stay Vorbis-compressed in memory so three acts don't cost ~20 MB of RAM.
    /// </summary>
    public class AudioImport : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Audio/")) return;
            var imp = (AudioImporter)assetImporter;
            bool musicFile = System.IO.Path.GetFileName(assetPath).StartsWith("music_");
            var s = imp.defaultSampleSettings;
            if (musicFile)
            {
                imp.forceToMono = false;
                s.loadType = AudioClipLoadType.CompressedInMemory;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.45f;
            }
            else
            {
                imp.forceToMono = true;
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.ADPCM;
            }
            imp.defaultSampleSettings = s;
            imp.loadInBackground = musicFile;
        }
    }
}
