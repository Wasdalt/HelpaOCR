using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ProjectX.Models.SelectionToolCropping;

public class TemporaryImageManager
{
    // Закрытое статическое поле, содержащее единственный экземпляр класса
    private static readonly Lazy<TemporaryImageManager> _instance = 
        new Lazy<TemporaryImageManager>(() => new TemporaryImageManager());

    // Закрытый конструктор, чтобы предотвратить создание экземпляров извне
    private TemporaryImageManager()
    {
        TemporaryImagePaths = new List<string>();
    }

    // Публичное статическое свойство для доступа к экземпляру класса
    public static TemporaryImageManager Instance => _instance.Value;

    // Список для хранения путей к временным изображениям
    public List<string> TemporaryImagePaths { get; }

    // Метод для добавления пути к временному изображению
    public void Add(string path)
    {
        if (!string.IsNullOrEmpty(path) && !TemporaryImagePaths.Contains(path))
        {
            TemporaryImagePaths.Add(path);
        }
    }

    // Метод для очистки списка временных изображений
    public void Clear()
    {
        TemporaryImagePaths.Clear();
    }

    // Метод для удаления всех временных изображений
    public void Cleanup()
    {
        foreach (var path in TemporaryImagePaths.Where(File.Exists).ToList())
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to delete temporary file {path}: {ex.Message}");
            }
        }

        Clear();
    }
}
