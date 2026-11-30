using FishNet.Object;
using PaperPushers.Interaction;
using PaperPushers.UI;
using PaperPushers.Voice;
using UnityEngine;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// Phase 5 content: each player's voice (3D AudioSource at the head + low-pass for walls + speaking icon), the
    /// reception PA microphone, a desk-phone line between the meeting room and the break room, and the voice HUD line.
    /// </summary>
    public static partial class DevSceneBuilder
    {
        private static void AddVoice(GameObject player)
        {
            var voiceGo = new GameObject("Voice");
            voiceGo.transform.SetParent(player.transform, false);
            voiceGo.transform.localPosition = new Vector3(0f, 1.7f, 0f); // mouth height

            AudioSource source = voiceGo.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = VoiceRules.MinDistance;
            source.maxDistance = VoiceRules.MaxDistance;
            source.dopplerLevel = 0f;
            source.spread = 0f;

            AudioLowPassFilter lowPass = voiceGo.AddComponent<AudioLowPassFilter>();
            lowPass.cutoffFrequency = VoiceRules.OpenCutoffHz;

            // "Speaking" icon above the name tag.
            TextMesh icon = CreateText("SpeakingIcon", player.transform, new Vector3(0f, 2.62f, 0f), "<)))", 0.04f, new Color(1f, 0.85f, 0.2f));
            icon.gameObject.AddComponent<Billboard>();
            icon.gameObject.SetActive(false);

            VoicePlayback playback = voiceGo.AddComponent<VoicePlayback>();
            SetProperty(playback, "source", p => p.objectReferenceValue = source);
            SetProperty(playback, "lowPass", p => p.objectReferenceValue = lowPass);
            SetProperty(playback, "speakingIcon", p => p.objectReferenceValue = icon.gameObject);
            SetProperty(playback, "speakerRoot", p => p.objectReferenceValue = player.transform);

            VoiceChat chat = player.AddComponent<VoiceChat>();
            SetProperty(chat, "playback", p => p.objectReferenceValue = playback);
        }

        private static void BuildVoiceProps()
        {
            Transform parent = new GameObject("VoiceProps").transform;

            // PA microphone on the reception desk.
            GameObject pa = Box("PaMicrophone", parent, new Vector3(-1.4f, 1.12f, -12.1f), new Vector3(0.12f, 0.25f, 0.12f), "Tech");
            pa.isStatic = false;
            pa.AddComponent<NetworkObject>();
            pa.AddComponent<PaMicrophone>();
            StandPoint(pa.transform, new Vector3(-1.4f, 0.08f, -10.9f), 180f);

            // One phone line: meeting room ↔ break room.
            DeskPhoneAt(parent, "DeskPhone_Meeting", new Vector3(13.2f, 0.81f, 10.6f), new Vector3(13.2f, 0.08f, 11.8f), 180f, "the break room");
            DeskPhoneAt(parent, "DeskPhone_Break", new Vector3(14.7f, 0.81f, -10.3f), new Vector3(14.7f, 0.08f, -9.2f), 180f, "the meeting room");
        }

        private static void DeskPhoneAt(Transform parent, string name, Vector3 position, Vector3 stand, float yaw, string otherEnd)
        {
            GameObject phone = Box(name, parent, position, new Vector3(0.25f, 0.12f, 0.2f), "Tech");
            phone.isStatic = false;
            phone.AddComponent<NetworkObject>();
            DeskPhone d = phone.AddComponent<DeskPhone>();
            SetProperty(d, "line", p => p.intValue = 1);
            SetProperty(d, "otherEnd", p => p.stringValue = otherEnd);
            StandPoint(phone.transform, stand, yaw);
        }

        private static void BuildVoiceHud(Transform hud)
        {
            UnityEngine.UI.Text status = UiText("VoiceStatus", hud, new Vector2(-470f, -320f), new Vector2(320f, 36f), 22, new Color(0.6f, 1f, 0.6f));
            status.alignment = TextAnchor.MiddleLeft;
            VoiceHud view = hud.gameObject.AddComponent<VoiceHud>();
            SetProperty(view, "statusText", p => p.objectReferenceValue = status);
        }
    }
}
