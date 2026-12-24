using System.IO;
using NUnit.Framework;
using TurtleLife.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace TurtleLife.Tests
{
    public sealed class DemoBuilderTests
    {
        [Test]
        public void MissingSceneDoesNotCausePrefabOverwrite()
        {
            const string prefab = "Assets/_Project/Prefabs/Turtle.prefab";
            string temporaryScene = AssetDatabase.GenerateUniqueAssetPath(
                "Assets/_Project/Scenes/CharacterDemoPreservationTest.unity");
            byte[] originalPrefab = File.ReadAllBytes(prefab);
            var active = SceneManager.GetActiveScene();
            bool emptyContext = string.IsNullOrEmpty(active.path);
            if (emptyContext)
            {
                Assert.That(active.isDirty || SceneManager.sceneCount != 1, Is.False,
                    "Save the untitled scene before running the builder test.");
                EditorSceneManager.OpenScene(CharacterDemoBuilder.ScenePath, OpenSceneMode.Single);
            }
            var buildScenes = System.Array.ConvertAll(EditorBuildSettings.scenes, s => s.path);
            try
            {
                CharacterDemoBuilder.CreateScene(temporaryScene);
                Assert.That(File.Exists(temporaryScene), Is.True);
                Assert.That(System.Array.ConvertAll(EditorBuildSettings.scenes, s => s.path), Is.EqualTo(buildScenes));
                Assert.That(File.ReadAllBytes(prefab), Is.EqualTo(originalPrefab), "Existing prefab must be reused verbatim.");
            }
            finally
            {
                AssetDatabase.DeleteAsset(temporaryScene);
                if (emptyContext) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        [Test]
        public void GeneratorDoesNotRunOnEditorLoad()
        {
            Assert.That(System.Attribute.IsDefined(typeof(CharacterDemoBuilder), typeof(InitializeOnLoadAttribute)), Is.False);
        }
    }
}
