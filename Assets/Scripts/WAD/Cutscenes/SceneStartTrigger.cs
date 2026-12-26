using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Playables;

public class SceneStartTrigger : MonoBehaviour
{
    public bool start_on_scene_loaded = false;
    public PlayableDirector cutscene_director;
    public UnityEvent[] additional_events_before_cutscene;

    public void PlayStartCutscene()
    {
        PlayCutscene();
    }

    void Start()
    {
        if (start_on_scene_loaded)
        {
            PlayCutscene();
        }
        else
        {
            Debug.Log($"{name} is disabled, no cutscene will be played");
        }
    }

    void PlayCutscene()
    {
        // Null guards: unassigned fields must not crash scene startup
        // every frame (Start() is called once, but
        // PlayStartCutscene() is public and can be triggered at any time).
        if (additional_events_before_cutscene != null)
        {
            foreach (UnityEvent ev in additional_events_before_cutscene)
            {
                if (ev != null) ev.Invoke();
            }
        }

        if (cutscene_director == null)
        {
            Debug.LogWarning($"[{name}] start_on_scene_loaded is enabled, but no 'Cutscene Director' is assigned.");
            return;
        }

        cutscene_director.Play();
    }
}
