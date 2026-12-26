#if UNITY_EDITOR

using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Cheats
{
    // IMPORTANT: isFallback=true applies to MonoBehaviour (not Object). With
    // typeof(Object), isFallback:false, this editor claims the Inspector
    // for ALL objects in the project (including assets). As a MonoBehaviour fallback,
    // it applies only where no more specific editor exists and then adds
    // the [EditorButton] buttons.
    [CustomEditor(typeof(MonoBehaviour), true, isFallback = true)]
    [CanEditMultipleObjects]
    public class ButtonEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();

            foreach(var target in targets)
            {
                var mis = target.GetType().GetMethods().Where(m => m.GetCustomAttributes().Any(a => a is EditorButtonAttribute));
                if (mis == null) continue;

                foreach(var mi in mis)
                {
                    var attribute = mi.GetCustomAttribute(typeof(EditorButtonAttribute)) as EditorButtonAttribute;
                    if (attribute == null) continue;

                    if (GUILayout.Button(attribute.Text)) {
                        mi.Invoke(target, null);
                    }
                }
            }
        }
    }
}

#endif