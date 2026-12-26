using System.Collections.Generic;
using UnityEngine;
using WAD.Inventory;
using WAD.Weapons;

namespace WAD.Radio
{
    [RequireComponent(typeof(Collider))]
    [RequireComponent(typeof(AudioSource))]
    public class RadioController : MonoBehaviour, IInteractable, IDamageable
    {
        public RadioProfileSO profile;
        public KeyCode toggleKey = KeyCode.R;
        [Min(1)] public int hitPointsToDestroy = 3;
        [Min(0f)] public float initialDistanceCompensation = 1f;

        private AudioSource staticSource;
        private AudioSource cassetteSource;
        private AudioSource recordingSource;
        private MusicCassetteSO loadedCassette;
        private int hitCount;
        private float nextRecordingTime;
        private bool isOn;
        private Transform player;
        private static readonly List<RadioController> radios = new List<RadioController>();

        public bool IsOn => isOn;
        public bool IsDestroyed => hitCount >= hitPointsToDestroy;
        public MusicCassetteSO LoadedCassette => loadedCassette;

        public string InteractionPrompt
        {
            get
            {
                if (loadedCassette != null) return "F - Cassette entnehmen";
                return "F - Cassette einlegen / " + toggleKey + " - Radio ein-/ausschalten";
            }
        }

        public static IReadOnlyList<RadioController> ActiveRadios => radios;

        private void Awake()
        {
            ConfigureSources();
            ScheduleRecording();
        }

        private void OnEnable()
        {
            radios.Add(this);
        }

        private void OnDisable()
        {
            radios.Remove(this);
        }

        private void ConfigureSources()
        {
            var sources = GetComponents<AudioSource>();
            staticSource = sources.Length > 0 ? sources[0] : gameObject.AddComponent<AudioSource>();
            cassetteSource = sources.Length > 1 ? sources[1] : gameObject.AddComponent<AudioSource>();
            recordingSource = sources.Length > 2 ? sources[2] : gameObject.AddComponent<AudioSource>();

            staticSource.playOnAwake = false;
            staticSource.loop = true;
            staticSource.spatialBlend = 1f;
            staticSource.dopplerLevel = 0f;
            staticSource.rolloffMode = AudioRolloffMode.Custom;

            cassetteSource.playOnAwake = false;
            cassetteSource.loop = true;
            cassetteSource.spatialBlend = 1f;

            recordingSource.playOnAwake = false;
            recordingSource.loop = false;
            recordingSource.spatialBlend = 1f;
        }

        private void Start()
        {
            player = FindPlayer();
        }

        private void Update()
        {
            if (player == null) player = FindPlayer();

            ApplyDistanceAudio();

            if (!isOn)
            {
                StopAllOutputs();
                return;
            }

            if (loadedCassette != null)
            {
                staticSource.Stop();
                recordingSource.Stop();
                if (loadedCassette.song != null && !cassetteSource.isPlaying)
                {
                    cassetteSource.clip = loadedCassette.song;
                    cassetteSource.volume = profile != null ? profile.cassetteVolume : 0.8f;
                    cassetteSource.Play();
                }
            }
            else
            {
                cassetteSource.Stop();
                if (profile != null && profile.staticLoop != null)
                {
                    if (staticSource.clip != profile.staticLoop) staticSource.clip = profile.staticLoop;
                    if (!staticSource.isPlaying) staticSource.Play();
                }

                if (profile != null && profile.recordings != null && profile.recordings.Length > 0 &&
                    Time.time >= nextRecordingTime && !recordingSource.isPlaying)
                {
                    AudioClip clip = profile.recordings[Random.Range(0, profile.recordings.Length)];
                    if (clip != null)
                    {
                        recordingSource.clip = clip;
                        recordingSource.volume = profile.recordingVolume;
                        recordingSource.Play();
                    }
                    ScheduleRecording();
                }
            }
        }

        private void ApplyDistanceAudio()
        {
            if (player == null) return;

            float distance = Vector3.Distance(player.position, transform.position);
            float maxDistance = profile != null ? profile.maxAudibleDistance : 35f;
            float minDistance = profile != null ? profile.minFullVolumeDistance : 4f;
            float normalized = Mathf.Clamp01((distance - minDistance) / Mathf.Max(1f, maxDistance - minDistance));
            float pitch = profile != null
                ? Mathf.Lerp(profile.nearPitch, profile.farPitch, normalized)
                : Mathf.Lerp(1f, 0.82f, normalized);

            staticSource.pitch = profile != null ? profile.staticBasePitch * pitch : pitch;
            cassetteSource.pitch = pitch;
            recordingSource.pitch = pitch;

            float distanceVolume = Mathf.Clamp01(1f - normalized);
            float volumeScale = initialDistanceCompensation * distanceVolume;
            if (profile != null)
            {
                staticSource.volume = profile.staticVolume * volumeScale;
                cassetteSource.volume = profile.cassetteVolume * volumeScale;
                recordingSource.volume = profile.recordingVolume * volumeScale;
            }
            else
            {
                staticSource.volume = 0.35f * volumeScale;
                cassetteSource.volume = 0.8f * volumeScale;
                recordingSource.volume = 0.75f * volumeScale;
            }

            staticSource.maxDistance = maxDistance;
            cassetteSource.maxDistance = maxDistance;
            recordingSource.maxDistance = maxDistance;
        }

        private void ScheduleRecording()
        {
            if (profile == null)
            {
                nextRecordingTime = Time.time + Random.Range(8f, 35f);
                return;
            }

            float min = Mathf.Max(0.5f, Mathf.Min(profile.recordingDelayRange.x, profile.recordingDelayRange.y));
            float max = Mathf.Max(min, Mathf.Max(profile.recordingDelayRange.x, profile.recordingDelayRange.y));
            nextRecordingTime = Time.time + Random.Range(min, max);
        }

        public void Toggle()
        {
            if (IsDestroyed) return;
            isOn = !isOn;
            if (!isOn) StopAllOutputs();
        }

        public void SetOn(bool value)
        {
            if (IsDestroyed) return;
            isOn = value;
            if (!isOn) StopAllOutputs();
        }

        public void Interact(PlayerInteraction interactor)
        {
            if (interactor == null || interactor.inventory == null) return;

            if (loadedCassette != null)
            {
                if (isOn)
                {
                    Toggle();
                    return;
                }

                if (interactor.inventory.AddItem(loadedCassette, 1))
                {
                    cassetteSource.Stop();
                    loadedCassette = null;
                }
                return;
            }

            var holder = interactor.weaponHolder;
            var heldCassette = holder != null ? holder.GetHeldCassette() : null;
            if (heldCassette != null)
            {
                if (interactor.inventory.RemoveItem(heldCassette.ItemId, 1))
                {
                    loadedCassette = heldCassette;
                    holder.ConsumeHeldCassette();
                    if (isOn && heldCassette.song != null)
                    {
                        cassetteSource.clip = heldCassette.song;
                        cassetteSource.Play();
                    }
                }
                return;
            }

            foreach (var stack in interactor.inventory.stacks)
            {
                if (stack?.itemAsset is MusicCassetteSO cassette)
                {
                    if (interactor.inventory.RemoveItem(cassette.ItemId, 1))
                    {
                        loadedCassette = cassette;
                        if (isOn && cassette.song != null)
                        {
                            cassetteSource.clip = cassette.song;
                            cassetteSource.Play();
                        }
                        return;
                    }
                }
            }
        }

        public void ApplyDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
        {
            if (amount <= 0f || IsDestroyed) return;
            hitCount++;
            if (hitCount >= hitPointsToDestroy)
            {
                isOn = false;
                StopAllOutputs();
                gameObject.SetActive(false);
            }
        }

        private void StopAllOutputs()
        {
            staticSource?.Stop();
            cassetteSource?.Stop();
            recordingSource?.Stop();
        }

        private static Transform FindPlayer()
        {
            var camera = Camera.main;
            if (camera != null) return camera.transform.root;
            return null;
        }
    }
}
