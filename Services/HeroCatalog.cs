using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;
using DeadlockFlowchart.Models;

namespace DeadlockFlowchart.Services;

public sealed class HeroCatalog
{
    private readonly Dictionary<string, HeroInfo> _heroes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BitmapImage> _images = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<HeroInfo> Heroes { get; private set; } = [];

    public void Load()
    {
        var root = AppContext.BaseDirectory;
        var jsonPath = Path.Combine(root, "Assets", "heroes.json");
        var json = File.ReadAllText(jsonPath);
        var heroes = JsonSerializer.Deserialize<List<HeroInfo>>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? [];

        foreach (var hero in heroes)
        {
            hero.ImagePath = Path.Combine(root, hero.File.Replace('/', Path.DirectorySeparatorChar));
            _heroes[hero.Id] = hero;
        }

        Heroes = heroes;
    }

    public HeroInfo? Get(string id) => _heroes.TryGetValue(id, out var hero) ? hero : null;

    public BitmapImage? GetImage(string id)
    {
        if (_images.TryGetValue(id, out var cached))
        {
            return cached;
        }

        var hero = Get(id);
        if (hero is null || !File.Exists(hero.ImagePath))
        {
            return null;
        }

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(hero.ImagePath, UriKind.Absolute);
        image.EndInit();
        image.Freeze();
        _images[id] = image;
        return image;
    }
}
