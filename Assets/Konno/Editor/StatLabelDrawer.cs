using UnityEditor;
using UnityEngine;

/// <summary>[StatLabel] の付いた項目を、日本語の名前・スライダー・HDR カラーで表示する</summary>
[CustomPropertyDrawer(typeof(StatLabelAttribute))]
public class StatLabelDrawer : PropertyDrawer
{
    static bool IsGroup(SerializedProperty p)
    {
        return p.propertyType == SerializedPropertyType.Generic && !p.isArray;
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        if (!IsGroup(property)) return EditorGUI.GetPropertyHeight(property, label, true);
        float h = EditorGUIUtility.singleLineHeight;
        if (!property.isExpanded) return h;
        var it = property.Copy();
        var end = property.GetEndProperty();
        bool enter = true;
        while (it.NextVisible(enter) && !SerializedProperty.EqualContents(it, end))
        {
            enter = false;
            h += EditorGUI.GetPropertyHeight(it, true) + EditorGUIUtility.standardVerticalSpacing;
        }
        return h + 4f;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        var a = (StatLabelAttribute)attribute;
        var content = new GUIContent(a.label, a.tip);

        if (IsGroup(property))
        {
            var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            property.isExpanded = EditorGUI.Foldout(line, property.isExpanded, content, true, EditorStyles.foldoutHeader);
            if (!property.isExpanded) return;
            EditorGUI.indentLevel++;
            float y = line.yMax + EditorGUIUtility.standardVerticalSpacing;
            var it = property.Copy();
            var end = property.GetEndProperty();
            bool enter = true;
            while (it.NextVisible(enter) && !SerializedProperty.EqualContents(it, end))
            {
                enter = false;
                float h = EditorGUI.GetPropertyHeight(it, true);
                EditorGUI.PropertyField(new Rect(position.x, y, position.width, h), it, true);
                y += h + EditorGUIUtility.standardVerticalSpacing;
            }
            EditorGUI.indentLevel--;
            return;
        }

        EditorGUI.BeginProperty(position, content, property);
        var type = property.propertyType;
        if (type == SerializedPropertyType.Float && a.hasRange)
        {
            EditorGUI.Slider(position, property, a.min, a.max, content);
        }
        else if (type == SerializedPropertyType.Integer && a.hasRange)
        {
            EditorGUI.IntSlider(position, property, (int)a.min, (int)a.max, content);
        }
        else if (type == SerializedPropertyType.Color)
        {
            EditorGUI.BeginChangeCheck();
            var c = EditorGUI.ColorField(position, content, property.colorValue, true, true, true);
            if (EditorGUI.EndChangeCheck()) property.colorValue = c;
        }
        else
        {
            EditorGUI.PropertyField(position, property, content, true);
        }
        EditorGUI.EndProperty();
    }
}
