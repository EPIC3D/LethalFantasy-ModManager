using System.IO;
using BepInEx;
using UnityEngine;

namespace LFSaveGuard
{
    [BepInPlugin("com.epicopy.lfsaveguard", "LethalFantasy Save Guard", "0.1.0")]
    public class Plugin : BaseUnityPlugin
    {
        void Awake() => Guard.Start(Path.Combine(Application.persistentDataPath, "kiri_save.json"), Path.Combine(Paths.GameRootPath, "ModManager", "saves"),
            Logger.LogInfo, Logger.LogWarning);
    }
}
