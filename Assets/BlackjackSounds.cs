using UnityEngine;

// Ses dosyasına ihtiyaç duymadan, kodla ses efektleri üretir.
// GameManager bu bileşeni bulamazsa kendisi ekler.
public class BlackjackSounds : MonoBehaviour
{
    [Range(0f, 1f)] public float volume = 0.6f;
    public bool muted = false;

    const int SampleRate = 44100;

    AudioSource source;
    AudioClip dealClip, flipClip, chipClip, winClip, blackjackClip, loseClip, pushClip;

    void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f; // 2D ses

        dealClip = NoiseBurst("Deal", 0.13f, 32f, 0.30f, 0.9f);
        flipClip = NoiseBurst("Flip", 0.09f, 55f, 0.55f, 0.7f);
        chipClip = ChipClick();
        winClip = Melody("Win", new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.11f, 0.45f);
        blackjackClip = Melody("Blackjack", new[] { 523.25f, 659.25f, 783.99f, 1046.5f, 783.99f, 1046.5f, 1318.5f }, 0.10f, 0.6f);
        loseClip = Melody("Lose", new[] { 392f, 329.63f, 261.63f }, 0.18f, 0.5f);
        pushClip = Melody("Push", new[] { 523.25f, 523.25f }, 0.12f, 0.3f);
    }

    public void PlayDeal() => Play(dealClip, Random.Range(0.9f, 1.15f));
    public void PlayFlip() => Play(flipClip, 1f);
    public void PlayChip() => Play(chipClip, Random.Range(0.95f, 1.08f));
    public void PlayWin() => Play(winClip, 1f);
    public void PlayBlackjack() => Play(blackjackClip, 1f);
    public void PlayLose() => Play(loseClip, 1f);
    public void PlayPush() => Play(pushClip, 1f);

    void Play(AudioClip clip, float pitch)
    {
        if (muted || clip == null || source == null) return;
        source.pitch = pitch;
        source.PlayOneShot(clip, volume);
    }

    // ---------- Ses üretimi ----------

    // Kart kayma sesi: süzülmüş, hızla sönen gürültü
    static AudioClip NoiseBurst(string name, float duration, float decay, float smoothing, float gain)
    {
        var rng = new System.Random(name.GetHashCode());
        int n = (int)(SampleRate * duration);
        float[] data = new float[n];
        float y = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float x = (float)(rng.NextDouble() * 2.0 - 1.0);
            y += smoothing * (x - y);                       // basit alçak geçiren filtre
            float attack = Mathf.Clamp01(t / 0.004f);       // tık sesini önler
            data[i] = y * attack * Mathf.Exp(-t * decay) * gain;
        }
        return Create(name, data);
    }

    // Jeton sesi: iki kısa metalik tık
    static AudioClip ChipClick()
    {
        int n = (int)(SampleRate * 0.16f);
        float[] data = new float[n];
        float[] starts = { 0f, 0.05f };
        foreach (float s in starts)
        {
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate - s;
                if (t < 0) continue;
                float env = Mathf.Exp(-t * 70f);
                data[i] += env * 0.35f * (Mathf.Sin(2 * Mathf.PI * 2900f * t) + 0.6f * Mathf.Sin(2 * Mathf.PI * 4350f * t));
            }
        }
        return Create("Chip", data);
    }

    // Kısa melodi (kazanma / kaybetme)
    static AudioClip Melody(string name, float[] notes, float noteLength, float gain)
    {
        int perNote = (int)(SampleRate * noteLength);
        int tail = (int)(SampleRate * 0.25f);
        float[] data = new float[perNote * notes.Length + tail];
        for (int k = 0; k < notes.Length; k++)
        {
            float f = notes[k];
            int start = k * perNote;
            int len = perNote + tail;
            for (int i = 0; i < len && start + i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Clamp01(t / 0.005f) * Mathf.Exp(-t * 9f);
                float wave = Mathf.Sin(2 * Mathf.PI * f * t) + 0.3f * Mathf.Sin(2 * Mathf.PI * f * 2f * t);
                data[start + i] += wave * env * gain * 0.5f;
            }
        }
        for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
        return Create(name, data);
    }

    static AudioClip Create(string name, float[] data)
    {
        AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
