using System;
using System.IO;

namespace DungeonGO2.Save
{
    /// <summary>
    /// 폴더 하나에 저장 파일을 두는 저장소. System.IO 만 쓰므로 터미널 테스트도 같은 파일을 컴파일해 실제 파일로 확인한다.
    /// </summary>
    public sealed class FileSaveStorage : ISaveStorage
    {
        private readonly string _folder;

        public FileSaveStorage(string folder)
        {
            if (string.IsNullOrEmpty(folder)) throw new ArgumentException("folder is empty");
            _folder = folder;
        }

        public string Folder => _folder;

        public byte[] Read(string name)
        {
            var path = PathOf(name);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        public void WriteDurably(string name, byte[] bytes)
        {
            Directory.CreateDirectory(_folder);
            using (var stream = new FileStream(PathOf(name), FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                // 운영체제 버퍼에 남기지 않고 디스크까지 내린 뒤에 이름을 바꿔야, 그 사이에 꺼져도 바꾼 파일이 비어 있지 않다.
                stream.Flush(true);
            }
        }

        public void Move(string from, string to) => File.Move(PathOf(from), PathOf(to));

        public void Delete(string name)
        {
            var path = PathOf(name);
            if (File.Exists(path)) File.Delete(path);
        }

        public bool Exists(string name) => File.Exists(PathOf(name));

        private string PathOf(string name)
        {
            if (string.IsNullOrEmpty(name) || name != Path.GetFileName(name)) throw new ArgumentException("name must be a file name: " + name);
            return Path.Combine(_folder, name);
        }
    }
}
