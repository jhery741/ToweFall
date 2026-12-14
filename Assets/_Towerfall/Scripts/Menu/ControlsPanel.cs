using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Towerfall.Menu
{
    /// <summary>
    /// Key bindings of the game actions (the project-wide actions the player controller and the bazooka read):
    /// one row per action, click the key and press the new one (Esc cancels). Overrides are saved by
    /// <see cref="GameSettings"/>. Keys handled directly by other scripts (V camera, Esc cursor) are shown as
    /// fixed text in the panel.
    /// </summary>
    public sealed class ControlsPanel : MonoBehaviour
    {
        [Serializable]
        public sealed class Row
        {
            public string action;          // e.g. "Player/Jump"
            public string part;            // composite part ("up", "down", ...) or empty
            public string defaultPath;     // the default keyboard/mouse binding of the row, e.g. "<Keyboard>/space"
            public Button button;
            public Text keyLabel;
        }

        [SerializeField] List<Row> rows = new();
        [SerializeField] Button resetButton;
        [SerializeField] Text hint;

        InputActionRebindingExtensions.RebindingOperation operation;

        public bool IsRebinding => operation != null;
        public IReadOnlyList<Row> Rows => rows;
        public Button ResetButton => resetButton;

        void Awake()
        {
            foreach (var row in rows)
            {
                var r = row;
                r.button.onClick.AddListener(() => StartRebind(r));
            }
            resetButton.onClick.AddListener(() => { Cancel(); GameSettings.ResetBindings(); RefreshLabels(); });
        }

        void OnEnable() => RefreshLabels();

        void OnDisable() => Cancel();

        /// <summary>Index of the row's binding in its action (matched by the default path, and the part for composites).</summary>
        public static int BindingIndex(InputAction action, string part, string defaultPath)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                var b = action.bindings[i];
                if (b.isComposite) continue;
                if (!string.IsNullOrEmpty(part) && (!b.isPartOfComposite || !string.Equals(b.name, part, StringComparison.OrdinalIgnoreCase))) continue;
                if (b.path == defaultPath) return i;
            }
            return -1;
        }

        public static InputAction Find(string action) => InputSystem.actions != null ? InputSystem.actions.FindAction(action, false) : null;

        public void RefreshLabels()
        {
            foreach (var row in rows)
            {
                var action = Find(row.action);
                int i = action != null ? BindingIndex(action, row.part, row.defaultPath) : -1;
                row.keyLabel.text = i < 0 ? "-" : InputControlPath.ToHumanReadableString(action.bindings[i].effectivePath,
                                                    InputControlPath.HumanReadableStringOptions.OmitDevice).ToUpperInvariant();
            }
            if (hint != null && operation == null) hint.text = "Pulsa una tecla para cambiarla.";
        }

        void StartRebind(Row row)
        {
            Cancel();
            var action = Find(row.action);
            if (action == null) return;
            int index = BindingIndex(action, row.part, row.defaultPath);
            if (index < 0) return;
            bool wasEnabled = action.enabled;
            action.Disable();
            row.keyLabel.text = "...";
            if (hint != null) hint.text = "Pulsa la nueva tecla (Esc: cancelar).";
            operation = action.PerformInteractiveRebinding(index)
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithControlsExcluding("<Pointer>/position")
                .WithControlsExcluding("<Pointer>/delta")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.1f)
                .OnComplete(op => Finish(action, wasEnabled, true))
                .OnCancel(op => Finish(action, wasEnabled, false))
                .Start();
        }

        void Finish(InputAction action, bool wasEnabled, bool save)
        {
            operation?.Dispose();
            operation = null;
            if (wasEnabled) action.Enable();
            if (save) GameSettings.SaveBindings();
            RefreshLabels();
        }

        void Cancel()
        {
            if (operation == null) return;
            operation.Cancel();
        }
    }
}
