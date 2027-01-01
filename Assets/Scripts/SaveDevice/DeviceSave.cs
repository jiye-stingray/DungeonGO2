using UnityEngine;

namespace DungeonGO2.Save
{
    /// <summary>기기의 저장 자리. 앱마다 주어지는 쓰기 폴더(Application.persistentDataPath) 안에 저장 파일을 둔다.</summary>
    public static class DeviceSave
    {
        private static SaveStore _store;

        /// <summary>
        /// 기기의 저장소. 앱이 켜져 있는 동안 같은 것을 돌려주어 읽기와 저장이 같은 저장소를 쓴다(<see cref="SaveStore.Save"/>).
        /// 메인 스레드에서 부른다(persistentDataPath 가 메인 스레드에서만 읽힌다).
        /// </summary>
        public static SaveStore Open() => _store ??= new SaveStore(new FileSaveStorage(Application.persistentDataPath));
    }
}
