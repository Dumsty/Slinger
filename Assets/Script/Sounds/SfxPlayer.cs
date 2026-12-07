using UnityEngine;

/// <summary>
/// Plays one-shot sounds without needing an AudioSource in the scene.
/// Every sound goes through the AudioListener, so the existing Settings
/// volume slider (AudioListener.volume) controls these too.
/// </summary>
public static class SfxPlayer
{
    /// <summary>Picks a random clip from an array (returns null if the array is empty).</summary>
    public static AudioClip Pick(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0) return null;
        return clips[Random.Range(0, clips.Length)];
    }

    /// <summary>Flat sound with no position: UI, your own hits, stingers.</summary>
    public static AudioSource Play2D(AudioClip clip, float volume = 1f, float pitchJitter = 0.05f)
    {
        return Play(clip, Vector3.zero, volume, pitchJitter, 0f, 1f, 50f);
    }

    /// <summary>Positional sound: the other player hears where it came from.</summary>
    public static AudioSource Play3D(AudioClip clip, Vector3 position, float volume = 1f,
                                     float pitchJitter = 0.05f, float minDistance = 2f, float maxDistance = 45f)
    {
        return Play(clip, position, volume, pitchJitter, 1f, minDistance, maxDistance);
    }

    private static AudioSource Play(AudioClip clip, Vector3 position, float volume, float pitchJitter,
                                    float spatialBlend, float minDistance, float maxDistance)
    {
        if (clip == null) return null;

        var go = new GameObject("SFX_" + clip.name);
        go.transform.position = position;

        var src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.clip = clip;
        src.volume = volume;
        src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        src.spatialBlend = spatialBlend;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = minDistance;
        src.maxDistance = maxDistance;
        src.dopplerLevel = 0f;
        src.Play();

        Object.Destroy(go, clip.length / Mathf.Max(0.01f, src.pitch) + 0.1f);
        return src;
    }
}
