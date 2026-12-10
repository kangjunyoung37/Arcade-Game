using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class TurnInPlaceClipUtility
{
    private const string MenuPath =
        "Tools/Animation/Create In-Place Turn Copy";

    private const string FacingName = "Facing";
    private const float MinimumClipLength = 0.01f;

    [MenuItem(MenuPath)]
    private static void CreateCopy()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Play 모드를 종료한 뒤 실행하세요.");
            return;
        }

        AnimationClip source = Selection.activeObject as AnimationClip;

        if (source == null)
        {
            Debug.LogWarning(
                "FBX 파일을 펼친 뒤 내부의 애니메이션 클립을 선택하세요.");
            return;
        }

        string sourcePath = AssetDatabase.GetAssetPath(source);

        if (string.IsNullOrEmpty(sourcePath) ||
            !sourcePath.StartsWith("Assets/", StringComparison.Ordinal))
        {
            Debug.LogWarning("Assets 폴더 안의 클립을 선택하세요.");
            return;
        }

        AnimationClip copy = UnityEngine.Object.Instantiate(source);
        copy.hideFlags = HideFlags.None;

        EditorCurveBinding[] bindings =
            AnimationUtility.GetCurveBindings(copy);

        int facingCurveCount = 0;
        int rootCurveCount = 0;

        foreach (EditorCurveBinding binding in bindings)
        {
            bool facingRotation = IsFacingRotation(binding);
            bool rootRotation = IsRootRotation(binding);

            if (!facingRotation && !rootRotation)
                continue;

            AnimationCurve originalCurve =
                AnimationUtility.GetEditorCurve(copy, binding);

            if (originalCurve == null || originalCurve.length == 0)
                continue;

            // 0으로 강제하지 않고 원래 시작값을 보존합니다.
            // Quaternion 성분과 좌표계 보정을 깨뜨리지 않기 위함입니다.
            float startValue = originalCurve[0].value;
            float startTime = originalCurve[0].time;

            float endTime = Mathf.Max(
                source.length,
                originalCurve[originalCurve.length - 1].time);

            endTime = Mathf.Max(
                endTime,
                startTime + MinimumClipLength);

            AnimationCurve constantCurve =
                AnimationCurve.Constant(
                    startTime,
                    endTime,
                    startValue);

            AnimationUtility.SetEditorCurve(
                copy,
                binding,
                constantCurve);

            if (facingRotation)
                facingCurveCount++;
            else
                rootCurveCount++;
        }

        if (facingCurveCount + rootCurveCount == 0)
        {
            UnityEngine.Object.DestroyImmediate(copy);

            Debug.LogWarning(
                "Facing 또는 루트 회전 커브를 찾지 못했습니다. " +
                "복사본은 생성하지 않았습니다.",
                source);

            return;
        }

        string folder = Path.GetDirectoryName(sourcePath)
            ?.Replace('\\', '/');

        string name =
            Path.GetFileNameWithoutExtension(sourcePath) + "_InPlace";

        string outputPath = AssetDatabase.GenerateUniqueAssetPath(
            $"{folder}/{name}.anim");

        copy.name = Path.GetFileNameWithoutExtension(outputPath);

        AssetDatabase.CreateAsset(copy, outputPath);
        AssetDatabase.SaveAssets();

        Selection.activeObject = copy;
        EditorGUIUtility.PingObject(copy);

        Debug.Log(
            $"In-place 복사본 생성: {outputPath}\n" +
            $"Facing 회전 커브: {facingCurveCount}, " +
            $"루트 회전 커브: {rootCurveCount}",
            copy);
    }

    private static bool IsFacingRotation(EditorCurveBinding binding)
    {
        if (binding.type != typeof(Transform))
            return false;

        string path = binding.path;

        bool isFacing =
            path == FacingName ||
            path.EndsWith("/" + FacingName, StringComparison.Ordinal);

        if (!isFacing)
            return false;

        string property = binding.propertyName;

        return property.StartsWith(
                   "m_LocalRotation.", StringComparison.Ordinal) ||
               property.StartsWith(
                   "localEulerAngles", StringComparison.Ordinal) ||
               property.StartsWith(
                   "m_LocalEulerAngles", StringComparison.Ordinal);
    }

    private static bool IsRootRotation(EditorCurveBinding binding)
    {
        if (binding.type != typeof(Animator))
            return false;

        // 임포트 과정에서 루트 모션으로 변환된 회전도 처리합니다.
        string property = binding.propertyName;

        return property.StartsWith(
                   "RootQ.", StringComparison.Ordinal) ||
               property.StartsWith(
                   "MotionQ.", StringComparison.Ordinal);
    }
}