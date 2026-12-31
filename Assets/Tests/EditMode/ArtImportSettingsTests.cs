using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DungeonGO2.Tests.EditMode
{
    /// <summary>
    /// Assets 아래의 모든 그림이 docs/art/style.md 의 "유니티 가져오기 설정"을 따르는지 확인한다.
    /// </summary>
    public class ArtImportSettingsTests
    {
        private const float PixelsPerUnit = 16f;

        /// <summary>이 프로젝트의 그림이 아닌, 패키지가 만들어 넣는 폴더.</summary>
        private static readonly string[] ExcludedFolders = { "Assets/TextMesh Pro/" };

        /// <summary>플랫폼별 덮어쓰기를 검사할 대상. 새 플랫폼으로 내보내게 되면 여기에 더한다.</summary>
        private static readonly string[] Platforms = { "Standalone", "Android", "iPhone", "WebGL" };

        /// <summary>
        /// 색과 투명도가 그대로 남는 형식. RGB16, RGBA16 은 색을 줄이고 RGB24 는 투명도를 버리므로 넣지 않는다.
        /// </summary>
        private static readonly TextureImporterFormat[] ColorPreservingFormats =
        {
            TextureImporterFormat.RGBA32,
            TextureImporterFormat.ARGB32,
        };

        /// <summary>TextureImporter 가 아닌 전용 임포터가 읽는 그림 파일.</summary>
        private static readonly string[] SpecialArtExtensions = { ".ase", ".aseprite", ".psd", ".psb" };

        /// <summary>애니메이션 프레임 파일의 이름 규칙(이름_f번호).</summary>
        private static readonly Regex AnimationFrameName = new Regex(@"_f\d+$");

        [Test]
        public void AllArt_FollowsStyleGuideImportSettings()
        {
            string[] paths = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Distinct()
                .Where(path => !ExcludedFolders.Any(path.StartsWith))
                .OrderBy(path => path)
                .ToArray();

            Assert.IsNotEmpty(paths, "검사할 그림을 찾지 못했다.");

            List<string> violations = paths
                .Select(path => (path, problems: FindProblems(path).ToArray()))
                .Where(result => result.problems.Length > 0)
                .Select(result => $"{result.path}: {string.Join(", ", result.problems)}")
                .ToList();

            Assert.IsEmpty(violations,
                $"그림 {paths.Length}개 중 {violations.Count}개가 docs/art/style.md 의 가져오기 설정과 다르다.\n"
                + string.Join("\n", violations));
        }

        private static IEnumerable<string> FindProblems(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
                return FindImporterProblems(path, importer);

            return SpecialArtExtensions.Contains(Path.GetExtension(path).ToLowerInvariant())
                ? FindImportedSpriteProblems(path)
                : Enumerable.Empty<string>();
        }

        private static IEnumerable<string> FindImporterProblems(string path, TextureImporter importer)
        {
            if (importer.textureType != TextureImporterType.Sprite)
                yield return $"Texture Type 이 {importer.textureType}";
            if (importer.filterMode != FilterMode.Point)
                yield return $"Filter Mode 가 {importer.filterMode}";
            if (!Mathf.Approximately(importer.spritePixelsPerUnit, PixelsPerUnit))
                yield return $"Pixels Per Unit 이 {importer.spritePixelsPerUnit}";
            if (importer.mipmapEnabled)
                yield return "밉맵이 켜짐";
            if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                yield return $"Compression 이 {importer.textureCompression}";

            importer.GetSourceTextureWidthAndHeight(out int width, out int height);
            int longestSide = Mathf.Max(width, height);
            if (importer.maxTextureSize < longestSide)
                yield return $"Max Size {importer.maxTextureSize} 가 원본 {longestSide}px 보다 작음";

            foreach (string platform in Platforms)
            {
                TextureImporterPlatformSettings settings = importer.GetPlatformTextureSettings(platform);
                if (!settings.overridden)
                    continue;
                if (!PreservesColors(settings))
                    yield return $"{platform} 덮어쓰기가 원본 색을 지키지 않음(형식 {settings.format}, 압축 {settings.textureCompression})";
                if (settings.maxTextureSize < longestSide)
                    yield return $"{platform} Max Size {settings.maxTextureSize} 가 원본 {longestSide}px 보다 작음";
            }

            if (IsAnimationFrame(path)
                && importer.spriteImportMode != SpriteImportMode.Single)
                yield return $"애니메이션 프레임의 Sprite Mode 가 {importer.spriteImportMode} (캔버스 전체를 쓰려면 Single)";
        }

        private static bool IsAnimationFrame(string path)
        {
            return AnimationFrameName.IsMatch(Path.GetFileNameWithoutExtension(path));
        }

        private static bool PreservesColors(TextureImporterPlatformSettings settings)
        {
            return settings.format == TextureImporterFormat.Automatic
                ? settings.textureCompression == TextureImporterCompression.Uncompressed
                : ColorPreservingFormats.Contains(settings.format);
        }

        /// <summary>Aseprite, PSD 처럼 전용 임포터를 쓰는 파일은 만들어진 스프라이트로 확인한다. Max Size 와 플랫폼별 덮어쓰기는 보지 않는다.</summary>
        private static IEnumerable<string> FindImportedSpriteProblems(string path)
        {
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
            if (sprites.Length == 0)
                yield return "스프라이트가 만들어지지 않음";
            if (IsAnimationFrame(path) && sprites.Length > 1)
                yield return $"애니메이션 프레임에 스프라이트가 {sprites.Length}개";

            foreach (Sprite sprite in sprites)
            {
                if (!Mathf.Approximately(sprite.pixelsPerUnit, PixelsPerUnit))
                    yield return $"{sprite.name} 의 Pixels Per Unit 이 {sprite.pixelsPerUnit}";
                if (sprite.texture.filterMode != FilterMode.Point)
                    yield return $"{sprite.name} 의 Filter Mode 가 {sprite.texture.filterMode}";
                if (sprite.texture.mipmapCount > 1)
                    yield return $"{sprite.name} 의 밉맵이 켜짐";
                if (UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsCompressedFormat(sprite.texture.graphicsFormat))
                    yield return $"{sprite.name} 의 텍스처가 압축됨";
            }
        }
    }
}
