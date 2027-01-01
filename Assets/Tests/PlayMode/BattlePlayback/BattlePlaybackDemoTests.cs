using System.Collections;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DungeonGO2.Tests.PlayMode.BattlePlayback
{
    /// <summary>데모 씬을 실제 프레임으로 켠다. 판 JSON 을 읽어 시작하고, 시간이 흐르고, 건너뛰면 전투가 끝난 모습이다.</summary>
    public class BattlePlaybackDemoTests
    {
        private const string Scene = "BattlePlaybackDemo";

        private Scene _previousScene;
        private Scene _scene;
        private BattleDemo _demo;

        /// <summary>데모 씬을 덧붙여 읽고 활성 씬으로 둔다. 데모는 이 씬 안에서만 찾는다.</summary>
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _previousScene = SceneManager.GetActiveScene();
            var before = SceneManager.sceneCount;
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Additive);
            _scene = SceneManager.GetSceneAt(before);
            Assert.AreEqual(Scene, _scene.name);
            SceneManager.SetActiveScene(_scene);
            yield return null;
            _demo = _scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<BattleDemo>(true)).FirstOrDefault(found => found != null);
        }

        /// <summary>원래 활성 씬으로 돌리고 데모 씬을 내린다. 남겨 두면 뒤에 도는 테스트의 카메라에 데모 유닛이 찍힌다.</summary>
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_previousScene.IsValid() && _previousScene.isLoaded) SceneManager.SetActiveScene(_previousScene);
            if (_scene.IsValid() && _scene.isLoaded) yield return SceneManager.UnloadSceneAsync(_scene);
        }

        [UnityTest]
        public IEnumerator Demo_ReadsTheBattleAndPlaysItInRealTime()
        {
            var demo = _demo;
            Assert.IsNotNull(demo, "데모 씬에 판을 읽는 곳이 있다");
            Assert.IsNotNull(demo.Script, "Start 에서 판을 읽어 돌렸다");
            Assert.AreEqual(Result.Win, demo.Script.Result);
            CollectionAssert.IsEmpty(demo.Script.Skipped, "판의 이벤트는 모두 재생이 안다");

            var director = demo.director;
            Assert.AreEqual(demo.Script.Start.Count, director.Views.Count(), "유닛마다 그림이 선다");
            var before = director.Cursor.PositionMs;
            for (var i = 0; i < 20; i++) yield return null;
            Assert.Greater(director.Cursor.PositionMs, before, "Update 마다 실제 시간만큼 간다");

            Assert.IsTrue(director.SetSpeed(3));
            var finished = 0;
            director.Finished += () => finished++;
            director.Skip();
            yield return null;

            Assert.IsTrue(director.IsFinished);
            Assert.AreEqual(1, finished);
            foreach (var unit in demo.Script.Final)
            {
                Assert.AreEqual(unit.IsAlive, director.ViewOf(unit.UnitId).Visible, "unit " + unit.UnitId);
                Assert.AreEqual(unit.ToString(), director.Cursor.Model[unit.UnitId].ToString());
            }
        }

        [UnityTest]
        public IEnumerator Demo_PlaysToTheEndOnItsOwn()
        {
            var demo = _demo;
            var director = demo.director;
            Assert.IsTrue(director.SetSpeed(demo.Script.SpeedOptions.Max()));
            var finished = 0;
            director.Finished += () => finished++;
            // 3배속이면 판 하나가 수십 초다. 프레임 시간을 늘려 기다리는 시간을 줄인다.
            var captureDeltaTime = Time.captureDeltaTime;
            Time.captureDeltaTime = 0.1f;
            try
            {
                for (var frame = 0; frame < 20000 && !director.IsFinished; frame++) yield return null;
            }
            finally
            {
                Time.captureDeltaTime = captureDeltaTime;
            }

            Assert.IsTrue(director.IsFinished, "끝까지 재생된다");
            Assert.AreEqual(1, finished);
            foreach (var unit in demo.Script.Final) Assert.AreEqual(unit.IsAlive, director.ViewOf(unit.UnitId).Visible, "unit " + unit.UnitId);
        }
    }
}
