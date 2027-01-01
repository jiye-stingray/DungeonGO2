using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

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

        /// <summary>파일 내용. 파일이나 폴더가 없을 때만 null 이고, 권한·입출력 오류는 예외 그대로 나간다(없는 것과 가르기 위해).</summary>
        public byte[] Read(string name)
        {
            var path = PathOf(name);
            try
            {
                return File.ReadAllBytes(path);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
        }

        public void WriteDurably(string name, byte[] bytes)
        {
            Directory.CreateDirectory(_folder);
            using (var stream = new FileStream(PathOf(name), FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                // 운영체제 버퍼에 남기지 않고 디스크까지 내린 뒤에 돌아가야, 저장소가 이 칸을 새 저장으로 친 뒤에 꺼져도 칸이 비어 있지 않다.
                stream.Flush(true);
            }
        }

        public void Delete(string name)
        {
            var path = PathOf(name);
            if (File.Exists(path)) File.Delete(path);
        }

        public IReadOnlyList<string> Names() =>
            Directory.Exists(_folder) ? Directory.GetFiles(_folder).Select(Path.GetFileName).ToList() : new List<string>();

        private string PathOf(string name)
        {
            if (string.IsNullOrEmpty(name) || name != Path.GetFileName(name)) throw new ArgumentException("name must be a file name: " + name);
            return Path.Combine(_folder, name);
        }
    }
}
