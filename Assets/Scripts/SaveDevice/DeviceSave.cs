using UnityEngine;

namespace DungeonGO2.Save
{
    /// <summary>기기의 저장 자리. 앱마다 주어지는 쓰기 폴더(Application.persistentDataPath) 안에 저장 파일을 둔다.</summary>
    public static class DeviceSave
    {
        /// <summary>
        /// 기기의 저장소를 연다. 메인 스레드에서 부른다(persistentDataPath 가 메인 스레드에서만 읽힌다).
        /// 저장은 <see cref="SaveStore.Load"/> 가 돌려준 <see cref="SaveLoad"/> 로만 한다.
        /// </summary>
        public static SaveStore Open() => new SaveStore(new FileSaveStorage(Application.persistentDataPath));
    }
}
