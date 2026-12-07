using UnityEngine;

/// <summary>
/// Plays a sound when this object appears, plus an optional loop while it exists.
/// Put it on network-spawned prefabs (Fireball, Blind Bolt, LightningBolt) and on
/// impact-effect prefabs. Those are created on BOTH players' machines, so both
/// players hear the sound with no extra networking code.
/// </summary>
public class SpawnSound : MonoBehaviour
{
    [Header("Plays once when the object appears (cast whoosh, zap, explosion)")]
    [SerializeField] private AudioClip[] spawnClips;
    [SerializeField, Range(0f, 1f)] private float spawnVolume = 0.8f;

    [Header("Optional: loops while the object exists (fireball fizz/whoosh)")]
    [SerializeField] private AudioClip travelLoop;
    [SerializeField, Range(0f, 1f)] private float travelVolume = 0.4f;

    [Header("3D range")]
    [SerializeField] private float minDistance = 2f;
    [SerializeField] private float maxDistance = 45f;

    private void Start()
    {
        SfxPlayer.Play3D(SfxPlayer.Pick(spawnClips), transform.position, spawnVolume, 0.06f, minDistance, maxDistance);

        if (travelLoop != null)
        {
            var loop = gameObject.AddComponent<AudioSource>();
            loop.playOnAwake = false;
            loop.clip = travelLoop;
            loop.loop = true;
            loop.volume = travelVolume;
            loop.spatialBlend = 1f;
            loop.rolloffMode = AudioRolloffMode.Linear;
            loop.minDistance = minDistance;
            loop.maxDistance = maxDistance;
            loop.dopplerLevel = 0f;
            loop.Play();
        }
    }
}
