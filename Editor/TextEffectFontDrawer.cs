using System.Collections.Generic;
using System.Linq;
using RiseOn.Core.Editor;
using RiseOn.Core.Editor.SearchWindow;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.TextEffect.Editor {
    [DrawerPriority(0, 0, 2001)]
    internal sealed class TextEffectFontDrawer<T> : OdinAttributeDrawer<TextEffectFontAttribute, T> where T : Object {
        protected override void DrawPropertyLayout(GUIContent label) {
            var rect = EditorGUILayout.GetControlRect(label != null);
            if (label != null) rect = EditorGUI.PrefixLabel(rect, label);
            var mixed = ValueEntry.ValueState is PropertyValueState.PrimitiveValueConflict or PropertyValueState.ReferenceValueConflict;
            ObjectField(rect, mixed ? null : ValueEntry.SmartValue, mixed ? "?" : "None", Open);

            void Open(Rect anchor) {
                var property = Property;
                var choices = new List<SearchChoice<T>> { new("None", null) };
                foreach (var path in AssetFindUtility.Paths("t:" + typeof(T).Name)) {
                    foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path).OfType<T>())
                        choices.Add(new SearchChoice<T>(asset.name + " · " + path, asset, icon: () => AssetPreview.GetMiniThumbnail(asset)));
                }
                ChoiceSearchWindow.Open(anchor, label?.text ?? property.NiceName, choices, (T picked) => {
                    property.Tree.DelayActionUntilRepaint(() => {
                        if (ReferenceEquals(picked, null) || picked != null && AssetDatabase.Contains(picked)) property.ValueEntry.WeakSmartValue = picked;
                    });
                }, selected: mixed ? null : ValueEntry.SmartValue);
            }
        }

        private static void ObjectField(Rect rect, Object asset, string empty, System.Action<Rect> pick) {
            var picker = new Rect(rect.xMax - Section.ButtonWidth, rect.y, Section.ButtonWidth, rect.height);
            var body = Rect.MinMaxRect(rect.x, rect.y, Mathf.Max(rect.x, picker.x), rect.yMax);
            var content = asset != null ? EditorGUIUtility.ObjectContent(asset, asset.GetType()) : new GUIContent(empty);
            GUI.Label(rect, GUIContent.none, EditorStyles.objectField);
            GUI.Label(body, content, Section.CutLabel);
            if (Section.IconButton(picker, SdfIconType.Search, "Choose")) pick(rect);
            var e = Event.current;
            if (asset != null && e.type is EventType.MouseDown && e.button is 0 && body.Contains(e.mousePosition)) {
                if (e.clickCount > 1) AssetDatabase.OpenAsset(asset);
                else EditorGUIUtility.PingObject(asset);
                e.Use();
            }
        }
    }
}