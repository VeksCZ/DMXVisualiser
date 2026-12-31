using System.Collections.Generic;
using UnityEngine;

// Nastavení → Sál: rozměry místnosti a uložené sály. Součást VisualizerMenu (VisualizerMenu.cs).
public partial class VisualizerMenu
{
    float stRoomW, stRoomD, stRoomH;
    string stRoomName = "";
    Vector2 roomScroll;

    // Kamery podle rozměrů: zadní stěna a DJ stůl stojí na místě, sál se prodlužuje dopředu
    void BuildCameras()
    {
        float back = scene.BackZ, front = scene.FrontZ, rig = back + 1.3f, far = front - 0.6f;
        float eye = Mathf.Min(1.7f, scene.ceiling - 0.2f);
        cams = new[]
        {
            new Cam { key = "camHost",  pos = new Vector3(0, eye, front - 1.5f),                       look = new Vector3(0, 1.6f, rig) },
            new Cam { key = "camFloor", pos = new Vector3(Mathf.Min(1.8f, scene.roomWidth * 0.5f - 0.5f), eye, Mathf.Min(rig + 6.5f, far)), look = new Vector3(0, 1.6f, rig) },
            new Cam { key = "camDJ",    pos = new Vector3(0, eye + 0.05f, rig + 1.1f),                 look = new Vector3(0, 1.0f, front) },
            new Cam { key = "camTop",   pos = new Vector3(0, scene.ceiling - 0.15f, Mathf.Min(rig + 4.5f, far)), look = new Vector3(0, 0f, rig + 1.2f) },
        };
    }

    void ShowRoom(float w, float d, float h)
    {
        if (scene == null || !scene.SetRoom(w, d, h)) return;
        BuildCameras();
        if (VRRig.IsVR || Camera.main == null) return;
        // zmenšení sálu nesmí nechat kameru za stěnou
        var t = Camera.main.transform;
        var p = t.position;
        p.x = Mathf.Clamp(p.x, -w * 0.5f + 0.3f, w * 0.5f - 0.3f);
        p.y = Mathf.Clamp(p.y, 0.2f, h - 0.15f);
        p.z = Mathf.Clamp(p.z, scene.BackZ + 0.3f, scene.FrontZ - 0.3f);
        t.position = p;
    }

    void LoadRoomEditor()
    {
        stRoomW = s.roomWidth; stRoomD = s.roomDepth; stRoomH = s.roomHeight;
        stRoomName = s.roomName ?? "";
    }

    float RoomSlider(string key, float v, float min, float max, float step)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(Loc.F(key, v.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)), sLabel, GUILayout.Width(150 * k));
        GUILayout.BeginVertical();
        GUILayout.Space(7 * k);
        v = GUILayout.HorizontalSlider(v, min, max);
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
        return Mathf.Clamp(Mathf.Round(v / step) * step, min, max);
    }

    void DrawRoom()
    {
        GUILayout.Label(Loc.T("roomSize"), sHead);
        stRoomW = RoomSlider("roomW", stRoomW, RoomPreset.MinW, RoomPreset.MaxW, 0.5f);
        stRoomD = RoomSlider("roomD", stRoomD, RoomPreset.MinD, RoomPreset.MaxD, 0.5f);
        stRoomH = RoomSlider("roomH", stRoomH, RoomPreset.MinH, RoomPreset.MaxH, 0.1f);
        GUILayout.Label(Loc.T("roomHint"), sDim);
        ShowRoom(stRoomW, stRoomD, stRoomH);

        GUILayout.Space(12 * k);
        GUILayout.Label(Loc.T("roomSaved"), sHead);
        GUILayout.BeginHorizontal();
        stRoomName = GUILayout.TextField(stRoomName, 60, sField);
        GUI.enabled = !string.IsNullOrWhiteSpace(stRoomName);
        if (GUILayout.Button(Loc.T("roomSave"), sButton, GUILayout.Width(130 * k)))
        {
            string n = stRoomName.Trim();
            s.rooms.RemoveAll(r => r.name == n);
            s.rooms.Insert(0, new RoomPreset { name = n, width = stRoomW, depth = stRoomD, height = stRoomH });
            s.Save();
            Flash(Loc.F("roomSavedMsg", n));
        }
        GUI.enabled = true;
        GUILayout.EndHorizontal();
        GUILayout.Space(4 * k);

        roomScroll = GUILayout.BeginScrollView(roomScroll, GUI.skin.box, GUILayout.Height(220 * k));
        if (s.rooms.Count == 0) GUILayout.Label(Loc.T("roomNone"), sDim);
        RoomPreset remove = null;
        foreach (var r in s.rooms)
        {
            GUILayout.BeginHorizontal();
            string size = Loc.F("roomDims", r.width.ToString("0.#"), r.depth.ToString("0.#"), r.height.ToString("0.#"));
            if (GUILayout.Button(r.name + "   " + size, sListItem))
            {
                stRoomW = r.width; stRoomD = r.depth; stRoomH = r.height;
                stRoomName = r.name;
                GUIUtility.keyboardControl = 0;
            }
            if (GUILayout.Button("×", sClose, GUILayout.Width(26 * k), GUILayout.Height(24 * k))) remove = r;
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();
        if (remove != null) { s.rooms.Remove(remove); s.Save(); }
        if (GUILayout.Button(Loc.T("roomDefault"), sButton, GUILayout.ExpandWidth(false)))
        {
            var r = new RoomPreset();
            stRoomW = r.width; stRoomD = r.depth; stRoomH = r.height;
            stRoomName = "";
        }
    }
}
