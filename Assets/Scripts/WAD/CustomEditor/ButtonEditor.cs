#if UNITY_EDITOR

using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Cheats
{
    // WICHTIG: isFallback=true auf MonoBehaviour (nicht Object). Mit
    // typeof(Object), isFallback:false beansprucht dieser Editor den Inspector
    // von ALLEN Objekten im Projekt (sogar Assets). Als Fallback auf MonoBehaviour
    // gilt er nur dort, wo kein spezifischerer Editor existiert, und fuegt dann
    // die [EditorButton]-Buttons hinzu.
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