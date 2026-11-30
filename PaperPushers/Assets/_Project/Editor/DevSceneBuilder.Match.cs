using FishNet.Object;
using PaperPushers.GameModes;
using PaperPushers.Match;
using PaperPushers.UI;
using UnityEditor;
using UnityEngine;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// Phase 3 content for the dev scene: the Slack Off mode asset, the networked "Match" object (match flow,
    /// teams, scores, Slacker Lists, awards, mode), team home zones in the open plan, and the match HUD.
    /// </summary>
    public static partial class DevSceneBuilder
    {
        private const string ModesDataDir = DataDir + "/Modes";
        private const string SlackOffPath = ModesDataDir + "/SlackOff.asset";

        private static GameModeDefinition EnsureSlackOffMode()
        {
            if (!AssetDatabase.IsValidFolder(ModesDataDir))
                AssetDatabase.CreateFolder(DataDir, "Modes");
            var existing = AssetDatabase.LoadAssetAtPath<GameModeDefinition>(SlackOffPath);
            if (existing != null)
                return existing;
            GameModeDefinition def = GameModeDefinition.Create("slack_off", "Slack Off", shiftRealSeconds: 600f, briefingSeconds: 5f,
                listSize: 3, contested: 1, oddTeamBonus: 1.25f, rotationHours: 2);
            AssetDatabase.CreateAsset(def, SlackOffPath);
            return def;
        }

        private static void BuildMatch()
        {
            GameModeDefinition mode = EnsureSlackOffMode();
            var go = new GameObject("Match");
            go.AddComponent<NetworkObject>();
            MatchController match = go.AddComponent<MatchController>();
            go.AddComponent<TeamManager>();
            go.AddComponent<ScoreSystem>();
            go.AddComponent<SlackerLists>();
            AwardTracker awards = go.AddComponent<AwardTracker>();
            SlackOffMode slackOff = go.AddComponent<SlackOffMode>();
            SetProperty(slackOff, "definition", p => p.objectReferenceValue = mode);
            SetProperty(slackOff, "awards", p => p.objectReferenceValue = awards);
            SetProperty(match, "gameMode", p => p.objectReferenceValue = slackOff);
            AddPenaltySystem(go, awards); // P4.3
            go.AddComponent<PaperPushers.Appearance.AppearanceRegistry>(); // P6.2
            go.AddComponent<LobbyReady>(); // P7.2
            go.AddComponent<PaperPushers.AI.NoiseBroadcaster>(); // P7.3
        }

        /// <summary>Team home zones: Accounts (blue) west, Marketing (orange) east of the open plan.</summary>
        private static void BuildHomeZones()
        {
            Transform parent = new GameObject("TeamZones").transform;
            Zone(parent, "Zone_Accounts", new Vector3(-9.5f, 0.012f, -1.5f), new Vector3(9f, 1f, 9f), "Zone_Accounts", TeamManager.AccountsColour);
            Zone(parent, "Zone_Marketing", new Vector3(2.5f, 0.012f, -1.5f), new Vector3(7f, 1f, 9f), "Zone_Marketing", TeamManager.MarketingColour);
            Sign(parent, "ACCOUNTS", new Vector3(-9.5f, 2.8f, -1.5f));
            Sign(parent, "MARKETING", new Vector3(2.5f, 2.8f, -1.5f));
        }

        private static void Zone(Transform parent, string name, Vector3 centre, Vector3 size, string material, Color colour)
        {
            Material mat = CreateTransparentMaterial(material, new Color(colour.r, colour.g, colour.b, 0.22f));
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.name = name;
            quad.transform.SetParent(parent, false);
            quad.transform.position = centre;
            quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(size.x, size.z, 1f);
            var r = quad.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>Clock, scores, team, Slacker List, briefing banner and results panel on the HUD canvas.</summary>
        private static void BuildMatchHud(Transform hud)
        {
            UnityEngine.UI.Text clock = UiText("Clock", hud, new Vector2(0f, 325f), new Vector2(300f, 56f), 40, Color.white);
            UnityEngine.UI.Text score = UiText("Scores", hud, new Vector2(0f, 282f), new Vector2(760f, 40f), 28, Color.white);
            UnityEngine.UI.Text team = UiText("Team", hud, new Vector2(480f, 325f), new Vector2(300f, 44f), 26, Color.white);
            UnityEngine.UI.Text list = UiText("SlackerList", hud, new Vector2(470f, 140f), new Vector2(320f, 220f), 22, Color.white);
            list.alignment = TextAnchor.UpperLeft;
            UnityEngine.UI.Text banner = UiText("Banner", hud, new Vector2(0f, 150f), new Vector2(1000f, 110f), 32, new Color(1f, 0.92f, 0.5f));

            var panel = new GameObject("ResultsPanel", typeof(RectTransform));
            panel.transform.SetParent(hud, false);
            var rt = (RectTransform)panel.transform;
            rt.sizeDelta = new Vector2(760f, 540f);
            rt.anchoredPosition = new Vector2(185f, 0f); // right of the lobby panel (P7.2)
            var bg = panel.AddComponent<UnityEngine.UI.Image>();
            bg.color = new Color(0.08f, 0.09f, 0.13f, 0.85f);
            bg.raycastTarget = false;
            UnityEngine.UI.Text results = UiText("ResultsText", panel.transform, Vector2.zero, new Vector2(740f, 500f), 26, Color.white);
            panel.SetActive(false);

            MatchHud view = hud.gameObject.AddComponent<MatchHud>();
            SetProperty(view, "clockText", p => p.objectReferenceValue = clock);
            SetProperty(view, "scoreText", p => p.objectReferenceValue = score);
            SetProperty(view, "teamText", p => p.objectReferenceValue = team);
            SetProperty(view, "listText", p => p.objectReferenceValue = list);
            SetProperty(view, "bannerText", p => p.objectReferenceValue = banner);
            SetProperty(view, "resultsPanel", p => p.objectReferenceValue = panel);
            SetProperty(view, "resultsText", p => p.objectReferenceValue = results);
        }
    }
}
