using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// ГОЛОСА. Персонажи говорят вслух — голосом Windows (встроенный русский синтезатор речи, обычно «Irina»).
// При первом запуске игра один раз превращает все реплики в звуковые файлы (в фоне, ~1–2 минуты)
// и кладёт их в папку на компьютере. Дальше реплики звучат сразу. Пока файл не готов — только субтитры.
// Разные персонажи — разная высота и скорость голоса. Голос звучит из того места, где стоит говорящий.
// Не Windows или нет русского голоса — игра работает как раньше, с субтитрами.
public class Voice : MonoBehaviour
{
    static Voice instance;
    static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    static readonly HashSet<string> loading = new HashSet<string>();
    static readonly Dictionary<string, string> wanted = new Dictionary<string, string>();   // имя файла -> строка задания
    static bool started;
    static string status = "";
    static bool voiceFemale = true;
    AudioSource flat;     // для рассказчика и сценок (без места)

    public static bool Enabled = true;
    public static string Status => status;

    // Кто как говорит: мужской или женский персонаж, насколько ниже/выше обычного
    class Profile { public bool male; public float pitch; public Profile(bool m, float p) { male = m; pitch = p; } }
    static readonly Dictionary<string, Profile> profiles = new Dictionary<string, Profile>
    {
        { "Рассказчик", new Profile(true, 0.9f) },
        { "Тото", new Profile(true, 0.93f) },
        { "Гедрик", new Profile(true, 0.8f) },
        { "Брам", new Profile(true, 0.84f) },
        { "Ульф", new Profile(true, 0.95f) },
        { "Йоста", new Profile(true, 1.04f) },
        { "Мира", new Profile(false, 1.03f) },
        { "Сив", new Profile(false, 0.97f) },
        { "Глашатай Вердана", new Profile(true, 0.9f) },
        { "Капитан Протоса", new Profile(true, 0.82f) },
        { "Солдат Протоса", new Profile(true, 0.88f) },
        { "Стражник Протоса", new Profile(true, 0.85f) },
        { "Шпак", new Profile(true, 1.3f) },
        { "Ойген", new Profile(true, 0.78f) },
        { "Лис", new Profile(true, 1.0f) },
        { "Офелий", new Profile(true, 0.76f) },
    };

    static Profile ProfileOf(string who) => who != null && profiles.TryGetValue(who, out Profile p) ? p : new Profile(true, 0.95f);

    // Итоговая высота звука: женский голос Windows для мужчин опускаем, мужской для женщин — поднимаем
    static float PitchOf(string who)
    {
        Profile p = ProfileOf(who);
        if (voiceFemale) return p.male ? p.pitch * 0.86f : p.pitch;
        return p.male ? p.pitch * 1.05f : p.pitch * 1.28f;
    }

    static string Key(string who, string text)
    {
        uint h = 2166136261;
        foreach (char c in (ProfileOf(who).male ? "m|" : "f|") + text) { h ^= c; h *= 16777619; }
        return "v" + h.ToString("x8");
    }

    static string Dir => Path.Combine(Application.persistentDataPath, "voice");

    static void Ensure()
    {
        if (instance != null) return;
        GameObject go = new GameObject("Voice");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<Voice>();
        instance.flat = go.AddComponent<AudioSource>();
        instance.flat.playOnAwake = false;
        instance.flat.spatialBlend = 0f;
    }

    // Заранее озвучить реплики. Можно звать сколько угодно раз: новые реплики допишутся и озвучатся следом.
    public static void Prepare(IEnumerable<KeyValuePair<string, string>> lines)
    {
        Ensure();
        foreach (var kv in lines) Want(kv.Key, kv.Value);
        Kick();
    }

    static void Want(string who, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        string k = Key(who, text);
        if (wanted.ContainsKey(k)) return;
        wanted[k] = (ProfileOf(who).male ? "m" : "f") + "|" + k + "|" + text.Replace("|", " ").Replace("\n", " ");
        dirty = true;
    }

    static System.Diagnostics.Process proc;
    static bool dirty;

    // Запустить озвучку (если она ещё не идёт и есть новые реплики)
    static void Kick()
    {
        if (!dirty) return;
        bool windows = Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer;
        if (!windows) { status = "голоса есть только на Windows"; dirty = false; return; }
        if (proc != null) { try { if (!proc.HasExited) return; } catch { } }
        dirty = false;
        started = true;
        try
        {
            Directory.CreateDirectory(Dir);
            var sb = new StringBuilder();
            foreach (var w in wanted.Values) sb.AppendLine(w);
            File.WriteAllText(Path.Combine(Dir, "lines.txt"), sb.ToString(), new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(Dir, "gen.ps1"), Script, new UTF8Encoding(true));
            var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Dir, "gen.ps1") + "\" -dir \"" + Dir + "\"")
            { CreateNoWindow = true, UseShellExecute = false, WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden };
            proc = System.Diagnostics.Process.Start(psi);
            if (status == "") status = "готовлю голоса...";
        }
        catch (System.Exception e) { status = "голоса недоступны: " + e.Message; }
    }

    const string Script =
@"param([string]$dir)
try {
  Add-Type -AssemblyName System.Speech
  $s = New-Object System.Speech.Synthesis.SpeechSynthesizer
  $v = $s.GetInstalledVoices() | Where-Object { $_.Enabled -and $_.VoiceInfo.Culture.Name -eq 'ru-RU' } | Select-Object -First 1
  if ($v -eq $null) { Set-Content -Path (Join-Path $dir 'status.txt') -Value 'none'; exit }
  $s.SelectVoice($v.VoiceInfo.Name)
  $g = [string]$v.VoiceInfo.Gender
  Set-Content -Path (Join-Path $dir 'status.txt') -Value ('work|' + $g + '|' + $v.VoiceInfo.Name)
  foreach ($line in Get-Content -Path (Join-Path $dir 'lines.txt') -Encoding UTF8) {
    $p = $line.Split('|', 3)
    if ($p.Length -lt 3) { continue }
    $out = Join-Path $dir ($p[1] + '.wav')
    if (Test-Path $out) { continue }
    $rate = 0
    if ($g -eq 'Female' -and $p[0] -eq 'm') { $rate = 1 }
    if ($g -eq 'Male' -and $p[0] -eq 'f') { $rate = -1 }
    $s.Rate = $rate
    $tmp = $out + '.tmp'
    $s.SetOutputToWaveFile($tmp)
    $s.Speak($p[2])
    $s.SetOutputToNull()
    Move-Item -Force $tmp $out
  }
  Set-Content -Path (Join-Path $dir 'status.txt') -Value ('done|' + $g + '|' + $v.VoiceInfo.Name)
} catch { Set-Content -Path (Join-Path $dir 'status.txt') -Value ('error|' + $_) }
";

    float pollTimer;
    void Update()
    {
        pollTimer -= Time.unscaledDeltaTime;
        if (pollTimer > 0f || wanted.Count == 0) return;
        pollTimer = 1f;
        Kick();
        try
        {
            string st = Path.Combine(Dir, "status.txt");
            if (File.Exists(st))
            {
                string s = File.ReadAllText(st).Trim();
                if (s.StartsWith("none")) status = "нет русского голоса Windows — только субтитры";
                else if (s.StartsWith("error")) status = "голоса: ошибка";
                else
                {
                    voiceFemale = !s.Contains("|Male|");
                    status = s.StartsWith("done") ? "" : "готовлю голоса... " + clips.Count + " / " + wanted.Count;
                }
            }
            int kicked = 0;
            foreach (string k in wanted.Keys)
            {
                if (clips.ContainsKey(k) || loading.Contains(k)) continue;
                string f = Path.Combine(Dir, k + ".wav");
                if (!File.Exists(f)) continue;
                loading.Add(k);
                StartCoroutine(Load(k, f));
                if (++kicked >= 6) break;
            }
        }
        catch { }
    }

    IEnumerator Load(string key, string file)
    {
        using (UnityWebRequest r = UnityWebRequestMultimedia.GetAudioClip("file:///" + file.Replace('\\', '/'), AudioType.WAV))
        {
            yield return r.SendWebRequest();
            if (r.result == UnityWebRequest.Result.Success)
            {
                AudioClip c = DownloadHandlerAudioClip.GetContent(r);
                if (c != null) clips[key] = c;
            }
        }
        loading.Remove(key);
    }

    // Оборвать голос «за кадром» (пропуск сценки)
    public static void StopFlat()
    {
        if (instance != null && instance.flat != null) instance.flat.Stop();
    }

    // Сказать реплику. at — кто говорит (null — голос «за кадром»). Возвращает длительность в секундах или -1, если голоса нет.
    public static float Speak(string who, string text, Transform at)
    {
        if (!Enabled) return -1f;
        Ensure();
        string k = Key(who, text);
        if (!clips.TryGetValue(k, out AudioClip clip) || clip == null) { Want(who, text); return -1f; }
        float pitch = PitchOf(who);
        AudioSource src;
        if (at != null)
        {
            src = at.GetComponent<AudioSource>();
            if (src == null)
            {
                src = at.gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1f;
                src.minDistance = 5f;
                src.maxDistance = 45f;
                src.rolloffMode = AudioRolloffMode.Linear;
            }
        }
        else src = instance.flat;
        src.Stop();
        src.pitch = pitch;
        src.clip = clip;
        src.volume = 1f;
        src.Play();
        return clip.length / pitch;
    }
}
