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
        // Null-Guards: ungewidmete Felder duerfen nicht den Start der Szene
        // pro Frame crashen (Start() wird einmalig aufgerufen, aber
        // PlayStartCutscene() ist oeffentlich und kann jederzeit feuern).
        if (additional_events_before_cutscene != null)
        {
            foreach (UnityEvent ev in additional_events_before_cutscene)
            {
                if (ev != null) ev.Invoke();
            }
        }

        if (cutscene_director == null)
        {
            Debug.LogWarning($"[{name}] start_on_scene_loaded ist an, aber kein 'Cutscene Director' zugewiesen.");
            return;
        }

        cutscene_director.Play();
    }
}
