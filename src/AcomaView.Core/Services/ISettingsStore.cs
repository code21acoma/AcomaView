using AcomaView.Core.Settings;

namespace AcomaView.Core.Services;

public interface ISettingsStore
{
    AppSettings Load();
    void Save(AppSettings settings);
}
