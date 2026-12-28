using UnityEngine;
using System;
using System.IO;

namespace WAD.UI
{
    public class WadSaveSystem : MonoBehaviour
    {
        string Path => System.IO.Path.Combine(Application.persistentDataPath, "save.json");
        public SaveData saveData;



        #region Configurations
        public static WadSaveSystem Instance { get; private set; }



        #endregion Configurations



        #region Initialization

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            saveData = Load();
            Debug.Log($"Save Data value on awake: {saveData.master_volume}");
            // var data = new SaveData
            // {
            //     master_volume = master_volume
            // };
        }

        private void Start()
        {
            Debug.Log($"Save Data value on start: {saveData.master_volume}");
        }

        private void OnDisable()
        {
            Save(saveData);
        }

        #endregion Initialization



        #region Functions

        public void Save(SaveData data)
        {
            File.WriteAllText(Path, JsonUtility.ToJson(data, true));
        }

        public SaveData Load()
        {
            return File.Exists(Path)
                ? JsonUtility.FromJson<SaveData>(File.ReadAllText(Path))
                : new SaveData();
        }

        #endregion Functions
    }

    [Serializable] public class SaveData
    {
        public float master_volume = 0;
    }
}