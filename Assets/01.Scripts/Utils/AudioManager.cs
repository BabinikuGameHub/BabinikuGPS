using System;
using UnityEngine;

/// <summary>
/// Lightweight audio service providing an optional Lo-Fi BGM slot,
/// procedural cozy sine-harmonic SFX chimes, and a persisted mute toggle.
/// </summary>
public class AudioManager : MonoBehaviour
{
    private const string MutePrefKey = "BabinikuGPS_Muted";
    private const int SampleRate = 22050;

    public static AudioManager Instance { get; private set; }

    [Header("Optional BGM (Lo-Fi)")]
    [SerializeField] private AudioClip _lofiBgmClip;
    [SerializeField] [Range(0f, 1f)] private float _bgmVolume = 0.25f;
    [SerializeField] [Range(0f, 1f)] private float _sfxVolume = 0.35f;

    private AudioSource _bgmSource;
    private AudioSource _sfxSource;

    private AudioClip _tapClip;
    private AudioClip _pinDropClip;
    private AudioClip _promoteClip;
    private AudioClip _settlementClip;
    private AudioClip _coinClip;

    public bool IsMuted { get; private set; }
    public event Action<bool> MuteChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    public static AudioManager EnsureInstance()
    {
        if (Instance != null)
            return Instance;

        AudioManager existing = FindObjectOfType<AudioManager>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("AudioManager");
        return go.AddComponent<AudioManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        IsMuted = PlayerPrefs.GetInt(MutePrefKey, 0) == 1;

        _bgmSource = gameObject.AddComponent<AudioSource>();
        _bgmSource.loop = true;
        _bgmSource.playOnAwake = false;
        _bgmSource.spatialBlend = 0f;
        _bgmSource.volume = _bgmVolume;

        _sfxSource = gameObject.AddComponent<AudioSource>();
        _sfxSource.loop = false;
        _sfxSource.playOnAwake = false;
        _sfxSource.spatialBlend = 0f;
        _sfxSource.volume = _sfxVolume;

        BuildProceduralClips();
        ApplyMuteState();

        if (_lofiBgmClip != null)
        {
            _bgmSource.clip = _lofiBgmClip;
            if (!IsMuted)
                _bgmSource.Play();
        }
    }

    private void OnDestroy()
    {
        DestroyClip(ref _tapClip);
        DestroyClip(ref _pinDropClip);
        DestroyClip(ref _promoteClip);
        DestroyClip(ref _settlementClip);
        DestroyClip(ref _coinClip);

        if (Instance == this)
            Instance = null;
    }

    public void ToggleMute()
    {
        SetMuted(!IsMuted);
    }

    public void SetMuted(bool muted)
    {
        if (IsMuted == muted)
            return;

        IsMuted = muted;
        PlayerPrefs.SetInt(MutePrefKey, IsMuted ? 1 : 0);
        PlayerPrefs.Save();
        ApplyMuteState();
        MuteChanged?.Invoke(IsMuted);
    }

    public void PlaySoftTap()
    {
        PlaySfx(_tapClip, 0.7f);
    }

    public void PlayPinDrop()
    {
        PlaySfx(_pinDropClip, 0.85f);
    }

    public void PlayPromoteChime()
    {
        PlaySfx(_promoteClip, 0.9f);
    }

    public void PlaySettlementChime()
    {
        PlaySfx(_settlementClip, 0.95f);
    }

    public void PlayCoinClaim()
    {
        PlaySfx(_coinClip, 0.9f);
    }

    private void PlaySfx(AudioClip clip, float volumeScale)
    {
        if (IsMuted || _sfxSource == null || clip == null)
            return;

        _sfxSource.PlayOneShot(clip, Mathf.Clamp01(_sfxVolume * volumeScale));
    }

    private void ApplyMuteState()
    {
        if (_bgmSource != null)
        {
            _bgmSource.mute = IsMuted;
            if (_lofiBgmClip != null)
            {
                if (IsMuted && _bgmSource.isPlaying)
                    _bgmSource.Pause();
                else if (!IsMuted && !_bgmSource.isPlaying)
                    _bgmSource.Play();
            }
        }

        if (_sfxSource != null)
            _sfxSource.mute = IsMuted;
    }

    private void BuildProceduralClips()
    {
        _tapClip = CreateSequenceClip("SfxTap", 0.09f, new[] { 523.25f, 659.25f }, 0.22f);
        _pinDropClip = CreateSequenceClip("SfxPinDrop", 0.16f, new[] { 392.00f, 587.33f }, 0.26f);
        _promoteClip = CreateSequenceClip("SfxPromote", 0.36f, new[] { 523.25f, 659.25f, 783.99f, 1046.50f }, 0.24f);
        _settlementClip = CreateSequenceClip("SfxSettle", 0.42f, new[] { 349.23f, 440.00f, 523.25f, 698.46f }, 0.25f);
        _coinClip = CreateSequenceClip("SfxCoin", 0.22f, new[] { 880.00f, 1318.51f }, 0.24f);
    }

    private static AudioClip CreateSequenceClip(
        string clipName,
        float totalSeconds,
        float[] frequencies,
        float peakGain)
    {
        int totalSamples = Mathf.Max(64, Mathf.RoundToInt(totalSeconds * SampleRate));
        float[] data = new float[totalSamples];

        int notes = Mathf.Max(1, frequencies.Length);
        int samplesPerNote = Mathf.Max(32, totalSamples / notes);

        for (int n = 0; n < notes; n++)
        {
            float freq = frequencies[n];
            int start = n * samplesPerNote;
            int end = (n == notes - 1) ? totalSamples : Math.Min(totalSamples, start + samplesPerNote);
            int noteLen = Math.Max(1, end - start);

            for (int i = start; i < end; i++)
            {
                float localT = (i - start) / (float)noteLen;
                float attack = Mathf.Clamp01(localT * 10f);
                float decay = Mathf.Exp(-localT * 3.8f);
                float phase = 2f * Mathf.PI * freq * ((i - start) / (float)SampleRate);
                float harmonic = 0.8f * Mathf.Sin(phase) + 0.2f * Mathf.Sin(phase * 2f);
                data[i] = harmonic * attack * decay * peakGain;
            }
        }

        AudioClip clip = AudioClip.Create(clipName, totalSamples, 1, SampleRate, false);
        clip.SetData(data, 0);
        clip.hideFlags = HideFlags.HideAndDontSave;
        return clip;
    }

    private static void DestroyClip(ref AudioClip clip)
    {
        if (clip != null)
        {
            Destroy(clip);
            clip = null;
        }
    }
}
