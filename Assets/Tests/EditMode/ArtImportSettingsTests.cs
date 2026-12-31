using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.U2D.Aseprite;
using UnityEditor.U2D.PSD;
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

        /// <summary>압축과 크기를 검사할 플랫폼. 새 플랫폼으로 내보내게 되면 여기에 더한다.</summary>
        private static readonly (string name, BuildTarget target)[] Platforms =
        {
            ("Standalone", BuildTarget.StandaloneWindows64),
            ("Android", BuildTarget.Android),
            ("iPhone", BuildTarget.iOS),
            ("WebGL", BuildTarget.WebGL),
        };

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
                .Select(path => (path, settings: ArtSettings.Read(path)))
                .Where(art => art.settings != null)
                .Select(art => (art.path, problems: FindProblems(art.path, art.settings).ToArray()))
                .Where(result => result.problems.Length > 0)
                .Select(result => $"{result.path}: {string.Join(", ", result.problems)}")
                .ToList();

            Assert.IsEmpty(violations,
                $"그림 {violations.Count}개가 docs/art/style.md 의 가져오기 설정과 다르다.\n"
                + string.Join("\n", violations));
        }

        private static IEnumerable<string> FindProblems(string path, ArtSettings settings)
        {
            if (settings.TextureType != TextureImporterType.Sprite)
                yield return $"Texture Type 이 {settings.TextureType}";
            if (settings.FilterMode != FilterMode.Point)
                yield return $"Filter Mode 가 {settings.FilterMode}";
            if (!Mathf.Approximately(settings.PixelsPerUnit, PixelsPerUnit))
                yield return $"Pixels Per Unit 이 {settings.PixelsPerUnit}";
            if (settings.MipmapEnabled)
                yield return "밉맵이 켜짐";
            if (AnimationFrameName.IsMatch(Path.GetFileNameWithoutExtension(path))
                && settings.SpriteMode != SpriteImportMode.Single)
                yield return $"애니메이션 프레임의 Sprite Mode 가 {settings.SpriteMode} (캔버스 전체를 쓰려면 Single)";

            foreach ((string name, BuildTarget target) in Platforms)
            {
                TextureImporterPlatformSettings platform = settings.GetEffectivePlatformSettings(name, target);
                if (!PreservesColors(platform))
                    yield return $"{name} 에서 원본 색을 지키지 않음(형식 {platform.format}, 압축 {platform.textureCompression})";
                if (platform.maxTextureSize < settings.SourceLongestSide)
                    yield return $"{name} 의 Max Size {platform.maxTextureSize} 가 원본 {settings.SourceLongestSide}px 보다 작음";
            }
        }

        private static bool PreservesColors(TextureImporterPlatformSettings settings)
        {
            return settings.format == TextureImporterFormat.Automatic
                ? settings.textureCompression == TextureImporterCompression.Uncompressed
                : settings.format == TextureImporterFormat.RGBA32;
        }

        /// <summary>임포터 종류와 관계없이 같은 규칙으로 검사하려고 모은 가져오기 설정.</summary>
        private sealed class ArtSettings
        {
            public TextureImporterType TextureType { get; private set; }
            public FilterMode FilterMode { get; private set; }
            public float PixelsPerUnit { get; private set; }
            public bool MipmapEnabled { get; private set; }
            public SpriteImportMode SpriteMode { get; private set; }

            /// <summary>원본의 긴 변. 원본 크기를 알려주지 않는 임포터는 0 이라 Max Size 검사에 걸리지 않는다.</summary>
            public int SourceLongestSide { get; private set; }

            /// <summary>플랫폼별 덮어쓰기가 있으면 그것을, 없으면 기본 설정을 돌려준다.</summary>
            public Func<string, BuildTarget, TextureImporterPlatformSettings> GetEffectivePlatformSettings { get; private set; }

            /// <summary>그림 파일이 아니면(씬 템플릿의 미리보기 등) null.</summary>
            public static ArtSettings Read(string path)
            {
                switch (AssetImporter.GetAtPath(path))
                {
                    case TextureImporter importer:
                        importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                        return new ArtSettings
                        {
                            TextureType = importer.textureType,
                            FilterMode = importer.filterMode,
                            PixelsPerUnit = importer.spritePixelsPerUnit,
                            MipmapEnabled = importer.mipmapEnabled,
                            SpriteMode = importer.spriteImportMode,
                            SourceLongestSide = Mathf.Max(width, height),
                            GetEffectivePlatformSettings = (name, _) =>
                            {
                                TextureImporterPlatformSettings platform = importer.GetPlatformTextureSettings(name);
                                return platform.overridden ? platform : importer.GetDefaultPlatformTextureSettings();
                            },
                        };
                    case AsepriteImporter importer:
                        return new ArtSettings
                        {
                            TextureType = importer.textureType,
                            FilterMode = importer.filterMode,
                            PixelsPerUnit = importer.spritePixelsPerUnit,
                            MipmapEnabled = importer.mipmapEnabled,
                            SpriteMode = importer.spriteImportMode,
                            GetEffectivePlatformSettings = (_, target) => importer.GetImporterPlatformSettings(target),
                        };
                    case PSDImporter importer:
                        return new ArtSettings
                        {
                            TextureType = importer.textureType,
                            FilterMode = importer.filterMode,
                            PixelsPerUnit = importer.spritePixelsPerUnit,
                            MipmapEnabled = importer.mipmapEnabled,
                            SpriteMode = importer.spriteImportMode,
                            GetEffectivePlatformSettings = (_, target) => importer.GetImporterPlatformSettings(target),
                        };
                    default:
                        return null;
                }
            }
        }
    }
}
