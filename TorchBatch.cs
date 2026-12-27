using System;
using System.Collections.Generic;
using System.Text;
using Colossal.Serialization.Entities;
using Colossal.UI.Binding;
using Game;
using Game.Common;
using Game.Effects;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using GTransform = Game.Objects.Transform;

namespace FraggnAUT.Torches
{
    public sealed partial class TorchModeUISystem
    {
        EntityQuery objects;
        readonly HashSet<Entity> known = new HashSet<Entity>();
        readonly List<Entity> targets = new List<Entity>();
        readonly List<Entity> pending = new List<Entity>();
        ValueBinding<int> clipboard, placement, areaTicket, areaStyle;
        ValueBinding<string> areaPoints, message, areaModel, placementModel;
        ValueBinding<int> cityCount;
        Entity newPrefab, areaPrefab;
        bool citywide;
        TorchStyle copied, preset, brush;
        TorchFields newFields, areaFields;
        bool hasCopy;
        uint lastVersion;
        float nextPoll, clearMessage;
        int ticket, sequence;
        Camera previewCamera;
        Vector3 previewPosition;
        Quaternion previewRotation;
        float previewFov, previewAspect;
        readonly List<int2> projected = new List<int2>();

        void CreateBatchBindings()
        {
            objects = GetEntityQuery(ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<GTransform>(),
                ComponentType.ReadOnly<EnabledEffect>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            AddBinding(areaModel = new ValueBinding<string>(Group, "areaModel", ""));
            AddBinding(placementModel = new ValueBinding<string>(Group, "placementModel", ""));
            AddBinding(cityCount = new ValueBinding<int>(Group, "cityCount", -1));
            AddBinding(clipboard = new ValueBinding<int>(Group, "clipboard", -1));
            AddBinding(placement = new ValueBinding<int>(Group, "placement", -1));
            AddBinding(areaTicket = new ValueBinding<int>(Group, "areaTicket", 0));
            AddBinding(areaStyle = new ValueBinding<int>(Group, "areaStyle", -1));
            AddBinding(areaPoints = new ValueBinding<string>(Group, "areaPoints", ""));
            AddBinding(message = new ValueBinding<string>(Group, "batchMessage", ""));
            AddBinding(new TriggerBinding<int>(Group, "copyStyle", CopyStyle));
            AddBinding(new TriggerBinding<int, int>(Group, "pasteStyle", PasteStyle));
            AddBinding(new TriggerBinding<int, int, int>(Group, "startPlacement", StartPlacement));
            AddBinding(new TriggerBinding<int>(Group, "stopPlacement", StopPlacement));
            AddBinding(new TriggerBinding<int, int, int>(Group, "beginArea", BeginArea));
            AddBinding(new TriggerBinding<string, int>(Group, "applyArea", ApplyArea));
            AddBinding(new TriggerBinding<int>(Group, "cancelArea", CancelArea));
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            if (clipboard == null) return;
            current = Entity.Null;
            token.Update(unchecked(++selectionToken));
            hasCopy = false;
            clipboard.Update(-1);
            DisablePlacement();
            CloseArea();
            Notify("");
        }

        void Notify(string text)
        {
            message.Update(text);
            clearMessage = text.Length == 0 ? 0f : UnityEngine.Time.unscaledTime + 3f;
        }

        void CopyStyle(int selectionId)
        {
            if (!Selected(selectionId) || ticket != 0) return;
            copied = ReadStyle(current);
            hasCopy = true;
            clipboard.Update(copied.Preview(TorchFields.All));
            Notify("Torch settings copied");
        }

        void PasteStyle(int fields, int selectionId)
        {
            if (!hasCopy || !Selected(selectionId) || ticket != 0 || !TorchStyle.Valid((TorchFields)fields)) return;
            Notify(ApplyStyle(current, copied, (TorchFields)fields) ? "Settings pasted" : "Already matches");
        }

        Entity Prefab(Entity e) => EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
        string ModelLabel(Entity prefab) => prefab == Entity.Null
            ? "All torches" : TorchPrefabs.Label(flames.Torches.Kind(prefab));

        // Scope 0 covers the fourteen models. Scope 1 compares the exact prefab,
        // so a wall torch never matches its standing counterpart.
        void StartPlacement(int fields, int scope, int selectionId)
        {
            if (!Selected(selectionId) || ticket != 0 || !TorchStyle.Valid((TorchFields)fields)) return;
            if (scope != 0 && scope != 1) return;
            newPrefab = scope == 1 ? Prefab(current) : Entity.Null;
            // Seed with existing torches before arming. Entity includes its generation,
            // so deleting and placing a new prop at the same index works too.
            known.Clear();
            FindTorches(false, true);
            preset = ReadStyle(current);
            newFields = (TorchFields)fields;
            placementModel.Update(ModelLabel(newPrefab));
            placement.Update(preset.Preview(newFields));
            Notify("");
        }

        void StopPlacement(int expected)
        {
            if (newFields == 0 || expected != preset.Preview(newFields)) return;
            if (Active) ApplyNew();
            DisablePlacement();
        }

        void DisablePlacement()
        {
            newFields = 0;
            newPrefab = Entity.Null;
            placementModel.Update("");
            placement.Update(-1);
            known.Clear();
            pending.Clear();
        }

        void UpdateBatch()
        {
            if (clearMessage > 0 && UnityEngine.Time.unscaledTime >= clearMessage) Notify("");
            if (ticket == 0 && newFields == 0) return;
            if (!Active || !flames.Torches.Ready)
            {
                CloseArea();
                DisablePlacement();
                return;
            }
            if (ticket != 0 && previewCamera != null && !SameView())
            {
                CloseArea();
                Notify("View changed. Select the area again.");
            }
            if (newFields != 0 && UnityEngine.Time.unscaledTime >= nextPoll)
            {
                nextPoll = UnityEngine.Time.unscaledTime + .2f;
                try { ApplyNew(); }
                catch (Exception ex)
                {
                    DisablePlacement();
                    Mod.Log.Error("New torch settings stopped: " + ex);
                }
            }
        }

        void ApplyNew()
        {
            FindTorches(true, true);
            foreach (Entity e in pending)
                if (Editable(e) && (newPrefab == Entity.Null || Prefab(e) == newPrefab))
                    ApplyStyle(e, preset, newFields);
            pending.Clear();
        }

        // Scan only when explicitly armed or drawing a box. No structural
        // changes until the native chunk handles are out of scope.
        void FindTorches(bool changesOnly, bool forPlacement)
        {
            pending.Clear();
            objects.CompleteDependency();
            uint stamp = EntityManager.GlobalSystemVersion;
            var refs = GetComponentTypeHandle<PrefabRef>(true);
            var ids = GetEntityTypeHandle();
            using (var chunks = objects.ToArchetypeChunkArray(Allocator.TempJob))
            {
                foreach (var chunk in chunks)
                {
                    if (changesOnly && !chunk.DidOrderChange(lastVersion) &&
                        !chunk.DidChange(ref refs, lastVersion)) continue;
                    var prefabs = chunk.GetNativeArray(ref refs);
                    var entities = chunk.GetNativeArray(ids);
                    for (int i = 0; i < chunk.Count; i++)
                    {
                        if (flames.Torches.Kind(prefabs[i].m_Prefab) < 0) continue;
                        Entity e = entities[i];
                        if (!forPlacement || (known.Add(e) && changesOnly)) pending.Add(e);
                    }
                }
            }
            if (forPlacement) lastVersion = stamp;
        }

        void BeginArea(int fields, int scope, int selectionId)
        {
            if (ticket != 0 || !Selected(selectionId) || !TorchStyle.Valid((TorchFields)fields)) return;
            if ((uint)scope > 2) return;
            citywide = scope == 2;
            areaPrefab = scope == 0 ? Entity.Null : Prefab(current);
            areaModel.Update(ModelLabel(areaPrefab));
            brush = ReadStyle(current);
            areaFields = (TorchFields)fields;
            areaStyle.Update(brush.Preview(areaFields));
            if (citywide)
            {
                // A city-wide edit always requires an exact model match and confirmation.
                FindTorches(false, false);
                targets.Clear();
                foreach (var e in pending)
                    if (Editable(e) && Prefab(e) == areaPrefab) targets.Add(e);
                pending.Clear();
                cityCount.Update(targets.Count);
            }
            else if (!PrepareView())
            {
                CloseArea();
                Notify("No active camera");
                return;
            }
            Notify("");
            if (unchecked(++sequence) == 0) sequence = 1;
            ticket = sequence;
            areaTicket.Update(ticket);
        }

        bool SameView() => previewCamera != null && previewCamera == FlameRenderSystem.GetCamera() &&
            Vector3.SqrMagnitude(previewCamera.transform.position - previewPosition) < .001f &&
            Quaternion.Angle(previewCamera.transform.rotation, previewRotation) < .1f &&
            Mathf.Abs(previewCamera.fieldOfView - previewFov) < .02f &&
            Mathf.Abs(previewCamera.aspect - previewAspect) < .001f;

        bool Project(Entity e, out int x, out int y)
        {
            x = y = 0;
            if (!Editable(e) || (areaPrefab != Entity.Null && Prefab(e) != areaPrefab)) return false;
            int kind = flames.Torches.Kind(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab);
            var t = EntityManager.GetComponentData<GTransform>(e);
            var a = t.m_Position + math.rotate(t.m_Rotation, TorchPrefabs.Offset(kind));
            var p = previewCamera.WorldToViewportPoint(new Vector3(a.x, a.y, a.z));
            if (!(p.z > 0 && p.x >= 0 && p.y >= 0 && p.x <= 1 && p.y <= 1)) return false;
            x = Mathf.RoundToInt(p.x * TorchSelection.Scale);
            y = Mathf.RoundToInt((1 - p.y) * TorchSelection.Scale);
            return true;
        }

        // Project once, then let the UI preview strokes locally. Recheck every
        // selected instance against the captured view and model on confirmation.
        bool PrepareView()
        {
            previewCamera = FlameRenderSystem.GetCamera();
            if (previewCamera == null) return false;
            previewPosition = previewCamera.transform.position;
            previewRotation = previewCamera.transform.rotation;
            previewFov = previewCamera.fieldOfView;
            previewAspect = previewCamera.aspect;
            FindTorches(false, false);
            var marks = new StringBuilder();
            foreach (var e in pending)
            {
                if (!Project(e, out int x, out int y)) continue;
                targets.Add(e);
                projected.Add(new int2(x, y));
                if (marks.Length > 0) marks.Append(' ');
                marks.Append(x).Append(',').Append(y);
            }
            pending.Clear();
            areaPoints.Update(marks.ToString());
            return true;
        }

        void ApplyArea(string mask, int expected)
        {
            if (ticket == 0 || ticket != expected || !TorchSelection.Valid(mask, targets.Count, citywide)) return;
            if (!Active || (!citywide && !SameView())) { CloseArea(); return; }
            int changed = 0;
            for (int i = 0; i < targets.Count; ++i)
            {
                Entity e = targets[i];
                if (citywide)
                {
                    if (areaPrefab == Entity.Null || !Editable(e) || Prefab(e) != areaPrefab) continue;
                }
                else if (mask[i] != '1' || !Project(e, out int x, out int y) ||
                         projected[i].x != x || projected[i].y != y) continue;
                if (ApplyStyle(e, brush, areaFields)) changed++;
            }
            CloseArea();
            Notify(changed == 0 ? "Already matches" : "Updated " + changed + (changed == 1 ? " torch" : " torches"));
        }

        void CancelArea(int expected)
        {
            if (expected == ticket) CloseArea();
        }

        void CloseArea()
        {
            targets.Clear();
            projected.Clear();
            previewCamera = null;
            citywide = false;
            areaFields = 0;
            areaPrefab = Entity.Null;
            areaModel.Update("");
            cityCount.Update(-1);
            areaPoints.Update("");
            areaStyle.Update(-1);
            ticket = 0;
            areaTicket.Update(0);
        }
    }
}
