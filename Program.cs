using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using OpenCvSharp;

namespace BotPescaV28Cs;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new FishingBotForm());
    }
}

public sealed class FishingBotForm : Form
{
    private record ScreenArea(int Top, int Left, int Width, int Height);

    private static readonly Dictionary<string, ScreenArea> Resolutions = new()
    {
        ["1920x1080"] = new(520, 720, 460, 100),
        ["1680x1050"] = new(505, 630, 402, 97),
        ["1600x900"]  = new(425, 600, 383, 83),
        ["1440x900"]  = new(433, 540, 345, 83),
        ["1400x1050"] = new(506, 510, 335, 97),
        ["1366x768"]  = new(361, 490, 327, 71),
        ["1360x768"]  = new(361, 488, 325, 71),
        ["1280x960"]  = new(462, 480, 307, 89),
        ["1280x800"]  = new(385, 485, 307, 74),
        ["1280x768"]  = new(361, 480, 307, 71),
        ["1280x720"]  = new(347, 480, 307, 67),
        ["1152x864"]  = new(416, 432, 276, 80),
        ["1024x768"]  = new(370, 384, 245, 71),
    };

    private const int VolumeThreshold = 5000;
    private const double DetectionThreshold = 0.6;
    private const double UiThreshold = 0.7;
    private const double NoCatchTimeoutSeconds = 300.0;
    private const double SpotJitterRadius = 15.0;
    private const double SpotRotateChanceOnReset = 0.50;
    private static readonly int[] ReloginCooldownMinutes = [40, 20, 10];
    private const double ReloginAttemptTimeout = 120.0;

    private ScreenArea _screenArea = Resolutions["1920x1080"];
    private volatile bool _isRunning;
    private volatile int _currentVolume;
    private string _botStatus = "PARADO";
    private int _fishingSuccessCount;
    private bool _useBaitEnabled;
    private bool _isPinned;

    private readonly List<System.Drawing.Point> _fishingPoints = [];
    private int _pointSlot;
    private int _activeSpotIndex;

    private double _lastSuccessfulCatchTime;
    private System.Drawing.Point? _cachedUsarPos;
    private readonly Dictionary<string, Mat?> _templateCache = [];
    private readonly object _templateLock = new();
    private readonly Random _rng = new();

    private CancellationTokenSource? _cts;
    private WasapiLoopbackCapture? _loopbackCapture;

    private readonly Button _btnStart;
    private readonly Button _btnStop;
    private readonly Label _lblCounter;
    private readonly Label _lblOnOff;
    private readonly Label _lblBaitStatus;
    private readonly ComboBox _comboRes;
    private readonly Button _btnFix;
    private readonly Label _lblStatus;
    private readonly RichTextBox _txtLog;
    private readonly System.Windows.Forms.Timer _uiTimer;
    private DateTime _lastHotkeyTime = DateTime.MinValue;

    public FishingBotForm()
    {
        Text = "Bot de Pesca Albion V28 (C#)";
        ClientSize = new System.Drawing.Size(450, 550);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        BackColor = Color.FromArgb(244, 244, 244);

        string iconPath = GetImgPath("pesca.ico");
        if (File.Exists(iconPath))
        {
            try { Icon = new Icon(iconPath); } catch { }
        }

        _btnStart = new Button
        {
            Text = "F2 Ligar",
            Font = new Font("Arial", 11, FontStyle.Bold),
            BackColor = Color.FromArgb(76, 175, 80),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Bounds = new Rectangle(20, 12, 130, 48)
        };
        _btnStart.Click += (_, _) => StartBot();

        _lblOnOff = new Label
        {
            Text = "OFF",
            Font = new Font("Arial", 16, FontStyle.Bold),
            ForeColor = Color.Red,
            TextAlign = ContentAlignment.MiddleCenter,
            Bounds = new Rectangle(165, 18, 120, 36)
        };

        _btnStop = new Button
        {
            Text = "F3 Desligar",
            Font = new Font("Arial", 11, FontStyle.Bold),
            BackColor = Color.FromArgb(244, 67, 54),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Bounds = new Rectangle(300, 12, 130, 48)
        };
        _btnStop.Click += (_, _) => StopBot();

        _lblCounter = new Label
        {
            Text = "Vezes Pescadas: 0",
            Font = new Font("Arial", 10, FontStyle.Bold),
            BackColor = Color.SkyBlue,
            BorderStyle = BorderStyle.FixedSingle,
            TextAlign = ContentAlignment.MiddleCenter,
            Bounds = new Rectangle(20, 70, 155, 28)
        };

        _lblBaitStatus = new Label
        {
            Text = "ISCAS OFF",
            Font = new Font("Arial", 10, FontStyle.Bold),
            BackColor = Color.LightGray,
            BorderStyle = BorderStyle.FixedSingle,
            TextAlign = ContentAlignment.MiddleCenter,
            Bounds = new Rectangle(295, 70, 135, 28)
        };

        var lblRes = new Label
        {
            Text = "Resolução:",
            Font = new Font("Arial", 10, FontStyle.Bold),
            Bounds = new Rectangle(55, 114, 85, 24)
        };

        _comboRes = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Arial", 10),
            Bounds = new Rectangle(145, 112, 145, 28)
        };
        _comboRes.Items.AddRange(Resolutions.Keys.Cast<object>().ToArray());
        _comboRes.SelectedItem = "1920x1080";
        _comboRes.SelectedIndexChanged += (_, _) =>
        {
            if (_comboRes.SelectedItem is string key && Resolutions.TryGetValue(key, out var area))
            {
                _screenArea = area;
                Log($"[+] Resolução alterada no HUD para: {key}");
            }
        };

        _btnFix = new Button
        {
            Text = "[ F ]",
            Font = new Font("Arial", 9, FontStyle.Bold),
            BackColor = Color.FromArgb(51, 51, 51),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Bounds = new Rectangle(305, 112, 70, 28)
        };
        _btnFix.Click += (_, _) => TogglePin();

        _lblStatus = new Label
        {
            Text = "PARADO",
            Font = new Font("Arial", 14, FontStyle.Bold),
            BackColor = Color.FromArgb(34, 34, 34),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.Fixed3D,
            TextAlign = ContentAlignment.MiddleCenter,
            Bounds = new Rectangle(75, 154, 300, 46)
        };

        var lblLog = new Label
        {
            Text = "LOG RODANDO",
            Font = new Font("Arial", 12, FontStyle.Bold),
            Bounds = new Rectangle(20, 214, 200, 24)
        };

        _txtLog = new RichTextBox
        {
            ReadOnly = true,
            Font = new Font("Consolas", 9),
            BackColor = Color.FromArgb(30, 30, 30),
            ForeColor = Color.Lime,
            Bounds = new Rectangle(20, 242, 410, 288)
        };

        Controls.AddRange([
            _btnStart, _lblOnOff, _btnStop, _lblCounter, _lblBaitStatus,
            lblRes, _comboRes, _btnFix, _lblStatus, lblLog, _txtLog
        ]);

        _uiTimer = new System.Windows.Forms.Timer { Interval = 100 };
        _uiTimer.Tick += OnUiTick;
        _uiTimer.Start();

        _cts = new CancellationTokenSource();
        Task.Run(() => StartAudioLoopback(_cts.Token));
        Task.Run(() => BotLoopAsync(_cts.Token));
    }

    private static string GetImgPath(string filename)
        => Path.Combine(AppContext.BaseDirectory, "imagens", filename);

    private Mat? GetTemplate(string filename)
    {
        lock (_templateLock)
        {
            if (_templateCache.TryGetValue(filename, out var cached))
                return cached;

            string path = GetImgPath(filename);
            if (!File.Exists(path))
            {
                _templateCache[filename] = null;
                return null;
            }

            Mat? mat = Cv2.ImRead(path, ImreadModes.Color);
            _templateCache[filename] = mat.Empty() ? null : mat;
            return _templateCache[filename];
        }
    }

    private void Log(string msg)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(() => Log(msg));
            return;
        }
        _txtLog.AppendText(msg + Environment.NewLine);
        _txtLog.ScrollToCaret();
    }

    private void TogglePin()
    {
        _isPinned = !_isPinned;
        TopMost = _isPinned;
        Opacity = _isPinned ? 0.5 : 1.0;
        _btnFix.Text = _isPinned ? "{ F }" : "[ F ]";
        _btnFix.BackColor = _isPinned ? Color.FromArgb(76, 175, 80) : Color.FromArgb(51, 51, 51);
        Log(_isPinned ? "[+] HUD fixado no topo com 50% de transparência." : "[-] HUD liberado e opacidade 100%.");
    }

    private void StartBot()
    {
        if (_isRunning) return;
        _isRunning = true;
        _lastSuccessfulCatchTime = NowSec();
        Log("\n[+] Bot LIGADO!");
    }

    private void StopBot()
    {
        if (!_isRunning) return;
        _isRunning = false;
        SendMouseUp();
        Log("\n[-] Bot DESLIGADO.");
    }

    private bool CheckAbortHotkey()
    {
        if (!IsKeyDown(Keys.F3)) return false;
        StopBot();
        return true;
    }

    private async Task DelayAbortableAsync(int ms, CancellationToken ct)
    {
        int remaining = ms;
        while (remaining > 0 && !ct.IsCancellationRequested)
        {
            if (!_isRunning || CheckAbortHotkey()) return;
            int step = Math.Min(50, remaining);
            await Task.Delay(step, ct);
            remaining -= step;
        }
    }

    private static double NowSec() => Environment.TickCount64 / 1000.0;

    private void CaptureFishingSpot()
    {
        var pos = Cursor.Position;
        if (_fishingPoints.Count < 2)
        {
            _fishingPoints.Add(pos);
            _activeSpotIndex = _fishingPoints.Count - 1;
            Log($"[+] Spot {_fishingPoints.Count} salvo em: X={pos.X}, Y={pos.Y}");
        }
        else
        {
            _fishingPoints[_pointSlot] = pos;
            _activeSpotIndex = _pointSlot;
            Log($"[~] Spot {_pointSlot + 1} reescrito para: X={pos.X}, Y={pos.Y}");
            _pointSlot = 1 - _pointSlot;
        }
    }

    private System.Drawing.Point JitterCoords(System.Drawing.Point basePt)
    {
        double angle = _rng.NextDouble() * Math.PI * 2.0;
        double dist = _rng.NextDouble() * SpotJitterRadius;
        return new System.Drawing.Point(
            (int)Math.Round(basePt.X + Math.Cos(angle) * dist),
            (int)Math.Round(basePt.Y + Math.Sin(angle) * dist));
    }

    private void MoveToSpot(bool forceRotate)
    {
        if (_fishingPoints.Count == 0) return;
        if (_fishingPoints.Count == 2 && (forceRotate || _rng.NextDouble() < 0.5))
            _activeSpotIndex = 1 - _activeSpotIndex;
        else if (_fishingPoints.Count == 1)
            _activeSpotIndex = 0;

        var target = JitterCoords(_fishingPoints[_activeSpotIndex]);
        Log($"[*] Reposicionando para o spot {_activeSpotIndex + 1} (X={target.X}, Y={target.Y})...");
        MoveMouseSmooth(target.X, target.Y, _rng.Next(200, 400));
    }

    private void RotateSpotOnReset()
    {
        if (_fishingPoints.Count == 2 && _rng.NextDouble() < SpotRotateChanceOnReset)
        {
            Log("[*] Rotacionando spot após reset/falha...");
            MoveToSpot(true);
        }
        else if (_fishingPoints.Count > 0)
        {
            var target = JitterCoords(_fishingPoints[_activeSpotIndex]);
            MoveMouseSmooth(target.X, target.Y, _rng.Next(200, 400));
        }
    }

    private async Task CastLineAsync(CancellationToken ct)
    {
        Log("[*] Jogando a vara...");
        SendMouseDown();
        await DelayAbortableAsync(_rng.Next(800, 1300), ct);
        SendMouseUp();
    }

    private async Task RecastAfterBaitAsync(CancellationToken ct)
    {
        if (_fishingPoints.Count == 0) return;
        var target = JitterCoords(_fishingPoints[_activeSpotIndex]);
        Log("[*] Retornando ao spot de pesca após usar isca...");
        MoveMouseSmooth(target.X, target.Y, _rng.Next(200, 400));
        await DelayAbortableAsync(300, ct);
        if (!_isRunning) return;
        Log("[+] Forçando arremesso da vara...");
        await CastLineAsync(ct);
    }

    private void StartAudioLoopback(CancellationToken ct)
    {
        try
        {
            var enumerator = new MMDeviceEnumerator();
            MMDevice? device = null;
            try
            {
                foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                {
                    if (dev.FriendlyName.Contains("Sonar", StringComparison.OrdinalIgnoreCase))
                    {
                        device = dev;
                        break;
                    }
                }
            }
            catch { }

            device ??= enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            _loopbackCapture = new WasapiLoopbackCapture(device);
            var fmt = _loopbackCapture.WaveFormat;
            bool isFloat = fmt.Encoding == WaveFormatEncoding.IeeeFloat && fmt.BitsPerSample == 32;

            _loopbackCapture.DataAvailable += (_, args) =>
            {
                if (!_isRunning)
                {
                    _currentVolume = 0;
                    return;
                }

                int maxPeak = 0;
                if (isFloat)
                {
                    for (int i = 0; i + 3 < args.BytesRecorded; i += 4)
                    {
                        float sample = BitConverter.ToSingle(args.Buffer, i);
                        if (float.IsNaN(sample) || float.IsInfinity(sample)) continue;
                        int scaled = (int)(Math.Min(1.0f, Math.Abs(sample)) * short.MaxValue);
                        if (scaled > maxPeak) maxPeak = scaled;
                    }
                }
                else
                {
                    for (int i = 0; i + 1 < args.BytesRecorded; i += 2)
                    {
                        short sample = BitConverter.ToInt16(args.Buffer, i);
                        int abs = sample == short.MinValue ? short.MaxValue : Math.Abs(sample);
                        if (abs > maxPeak) maxPeak = abs;
                    }
                }
                _currentVolume = maxPeak;
            };

            _loopbackCapture.StartRecording();
            Log($"[+] Captura de áudio Loopback (WASAPI) ativada! ({fmt.Encoding} {fmt.BitsPerSample}b)");

            ct.WaitHandle.WaitOne();
        }
        catch (Exception ex)
        {
            Log($"[-] Erro na captura de áudio: {ex.Message}");
        }
        finally
        {
            try { _loopbackCapture?.StopRecording(); _loopbackCapture?.Dispose(); } catch { }
        }
    }

    private static Bitmap CaptureRegion(ScreenArea area)
    {
        var bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(area.Left, area.Top, 0, 0, new System.Drawing.Size(area.Width, area.Height));
        return bmp;
    }

    private static Mat BitmapToMat(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            return Mat.FromPixelData(bmp.Height, bmp.Width, MatType.CV_8UC3, data.Scan0, data.Stride).Clone();
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    private (bool found, OpenCvSharp.Point loc, int width) DetectBobber()
    {
        var template = GetTemplate("bobber.png");
        using var bmp = CaptureRegion(_screenArea);
        if (template == null) return (false, default, bmp.Width);

        using var frame = BitmapToMat(bmp);
        using var result = new Mat();
        Cv2.MatchTemplate(frame, template, result, TemplateMatchModes.CCoeffNormed);
        Cv2.MinMaxLoc(result, out _, out double maxVal, out _, out var maxLoc);
        return (maxVal > DetectionThreshold, maxLoc, frame.Width);
    }

    private (bool found, System.Drawing.Point clickPt) FindImage(string filename, double threshold, bool click)
    {
        var template = GetTemplate(filename);
        if (template == null) return (false, default);

        var bounds = Screen.PrimaryScreen!.Bounds;
        using var bmp = CaptureRegion(new ScreenArea(bounds.Top, bounds.Left, bounds.Width, bounds.Height));
        using var frame = BitmapToMat(bmp);
        using var result = new Mat();
        Cv2.MatchTemplate(frame, template, result, TemplateMatchModes.CCoeffNormed);
        Cv2.MinMaxLoc(result, out _, out double maxVal, out _, out var maxLoc);

        if (maxVal < threshold) return (false, default);
        if (!click) return (true, default);

        int marginX = (int)(template.Width * 0.2);
        int marginY = (int)(template.Height * 0.2);
        int cx = maxLoc.X + _rng.Next(marginX, Math.Max(marginX + 1, template.Width - marginX)) + bounds.Left;
        int cy = maxLoc.Y + _rng.Next(marginY, Math.Max(marginY + 1, template.Height - marginY)) + bounds.Top;

        MoveMouseSmooth(cx, cy, _rng.Next(300, 700));
        Thread.Sleep(_rng.Next(100, 200));
        LeftClick();
        return (true, new System.Drawing.Point(cx, cy));
    }

    private bool SmartClickUsar()
    {
        if (_cachedUsarPos is { } cached)
        {
            try
            {
                int x = cached.X + _rng.Next(-3, 4);
                int y = cached.Y + _rng.Next(-3, 4);
                Log($"[+] Usando cache do 'usar' em X={x}, Y={y}");
                MoveMouseSmooth(x, y, _rng.Next(200, 400));
                Thread.Sleep(_rng.Next(100, 200));
                LeftClick();
                return true;
            }
            catch { _cachedUsarPos = null; }
        }

        Log("[*] Procurando botão 'usar.png' na tela...");
        var (ok, pt) = FindImage("usar.png", UiThreshold, click: true);
        if (!ok) return false;
        _cachedUsarPos = pt;
        Log($"[+] Coordenada do 'usar' salva em X={pt.X}, Y={pt.Y}");
        return true;
    }

    private async Task<bool> DoMinigameAsync(CancellationToken ct)
    {
        Log("[!] Som detectado! Tentando fisgar...");
        LeftClick();

        double start = NowSec();
        bool started = false;
        while (_isRunning && NowSec() - start < 1.5)
        {
            if (CheckAbortHotkey()) return false;
            if (DetectBobber().found) { started = true; break; }
            await Task.Delay(50, ct);
        }

        if (!started)
        {
            Log("[-] Alarme falso. Recastando imediatamente...");
            SendMouseUp();
            RotateSpotOnReset();
            return false;
        }

        Log("[!] Combatendo no minigame...");
        int missing = 0;
        while (_isRunning)
        {
            if (CheckAbortHotkey()) break;
            var (valid, loc, width) = DetectBobber();
            if (valid)
            {
                missing = 0;
                if (loc.X < width / 2.0) SendMouseDown();
                else SendMouseUp();
            }
            else if (++missing >= 20)
            {
                break;
            }
            await Task.Delay(15, ct);
        }

        SendMouseUp();
        return true;
    }

    private async Task<(bool continuar, int failures)> HandleNoCatchTimeoutAsync(int failures, CancellationToken ct)
    {
        Log("\n[!] 5 minutos sem pescar nada! Verificando banner na tela...");
        SendMouseUp();

        if (FindImage("versaoerro.png", 0.8, false).found)
        {
            Log("[!] ERRO CRÍTICO: Versão incorreta detectada! Desligando.");
            _isRunning = false;
            _botStatus = "VERSAO INCORRETA";
            return (false, failures);
        }

        bool hasBanner = FindImage("banner.png", 0.6, false).found || FindImage("entrarnomundo.png", 0.8, false).found;
        if (!hasBanner)
        {
            Log("[*] Nenhum banner encontrado. Reiniciando pesca (R)...");
            PressKey(Keys.R);
            await DelayAbortableAsync(500, ct);
            RotateSpotOnReset();
            _lastSuccessfulCatchTime = NowSec();
            return (true, failures);
        }

        _cachedUsarPos = null;
        int cooldownMins = ReloginCooldownMinutes[Math.Min(failures, ReloginCooldownMinutes.Length - 1)];
        _botStatus = $"COOLDOWN {cooldownMins}M";
        Log($"[!] Banner detectado! Pausa de {cooldownMins} min (Falhas: {failures}/3)...");
        await DelayAbortableAsync(cooldownMins * 60 * 1000, ct);
        if (!_isRunning) return (false, failures);

        _botStatus = "RECONECTANDO";
        bool enteredWorld = false;
        double start = NowSec();
        while (_isRunning && NowSec() - start < ReloginAttemptTimeout)
        {
            if (CheckAbortHotkey()) return (false, failures);
            if (FindImage("versaoerro.png", 0.8, false).found)
            {
                _isRunning = false;
                _botStatus = "VERSAO INCORRETA";
                return (false, failures);
            }

            int delay = _rng.Next(5000, 10000);
            if (FindImage("ok.png", 0.85, true).found) await DelayAbortableAsync(delay, ct);
            else if (FindImage("reconectar.png", 0.8, true).found) await DelayAbortableAsync(delay, ct);
            else if (FindImage("acessar.png", 0.8, true).found) await DelayAbortableAsync(delay, ct);
            else if (FindImage("entrarnomundo.png", 0.8, true).found || FindImage("entrarnomundo2.png", 0.8, true).found)
            {
                enteredWorld = true;
                break;
            }
            await DelayAbortableAsync(_rng.Next(2000, 4000), ct);
        }

        if (!_isRunning) return (false, failures);

        if (!enteredWorld)
        {
            failures++;
            Log($"[!] Não chegou ao 'Entrar no Mundo' (Falha {failures}/3).");
            if (failures >= 3)
            {
                _isRunning = false;
                _botStatus = "FALHA RELOGIN";
                return (false, failures);
            }
            _lastSuccessfulCatchTime = NowSec() - NoCatchTimeoutSeconds;
            return (true, failures);
        }

        _botStatus = "CARREGANDO MAPA";
        await DelayAbortableAsync(30_000, ct);
        if (!_isRunning) return (false, failures);
        await DelayAbortableAsync(1_000, ct);
        PressKey(Keys.Escape);
        await DelayAbortableAsync(5_000, ct);
        if (!_isRunning) return (false, failures);
        PressKey(Keys.Escape);
        await DelayAbortableAsync(1_500, ct);
        _botStatus = "PREPARANDO";
        await DelayAbortableAsync(_rng.Next(4000, 7000), ct);
        MoveToSpot(false);
        await DelayAbortableAsync(_rng.Next(500, 1000), ct);

        _lastSuccessfulCatchTime = NowSec();
        Log("[*] Reconexão concluída!");
        return (true, 0);
    }

    private async Task BotLoopAsync(CancellationToken ct)
    {
        Log("==================================================");
        Log(" Bot de Pesca Otimizado v28 (C#)");
        Log(" [F1] Gravar até 2 Locais | [F4] Iscas");
        Log("==================================================");

        _lastSuccessfulCatchTime = NowSec();
        int reloginFailures = 0;

        while (!ct.IsCancellationRequested)
        {
            if (!_isRunning)
            {
                _botStatus = "PARADO";
                await Task.Delay(100, ct);
                continue;
            }

            if (NowSec() - _lastSuccessfulCatchTime > NoCatchTimeoutSeconds)
            {
                var (cont, f) = await HandleNoCatchTimeoutAsync(reloginFailures, ct);
                reloginFailures = f;
                if (!_isRunning || !cont) continue;
            }

            _botStatus = "CASTANDO";
            await CastLineAsync(ct);
            if (!_isRunning) continue;

            _botStatus = "ESPERANDO (Delay)";
            await DelayAbortableAsync(1500, ct);
            if (!_isRunning) continue;

            _botStatus = "PESCANDO";
            bool caught = false;
            bool timedOut = false;
            double deadline = _lastSuccessfulCatchTime + NoCatchTimeoutSeconds;

            while (_isRunning)
            {
                if (CheckAbortHotkey()) break;
                if (_currentVolume > VolumeThreshold)
                {
                    _botStatus = "FISGANDO";
                    caught = await DoMinigameAsync(ct);
                    break;
                }
                if (NowSec() >= deadline)
                {
                    timedOut = true;
                    break;
                }
                await Task.Delay(100, ct);
            }

            if (!_isRunning) continue;
            if (timedOut)
            {
                var (_, f) = await HandleNoCatchTimeoutAsync(reloginFailures, ct);
                reloginFailures = f;
                continue;
            }
            if (!caught) continue;

            _lastSuccessfulCatchTime = NowSec();
            _fishingSuccessCount++;
            Log($"[*] Peixe capturado! (Total: {_fishingSuccessCount}).");

            if (_useBaitEnabled && _fishingSuccessCount % 10 == 0)
            {
                _botStatus = "USANDO ISCA";
                if (SmartClickUsar())
                {
                    await DelayAbortableAsync(800, ct);
                    await RecastAfterBaitAsync(ct);
                }
                else
                {
                    _useBaitEnabled = false;
                    _cachedUsarPos = null;
                }
                await DelayAbortableAsync(500, ct);
            }

            MoveToSpot(false);
            _botStatus = "COOLDOWN (5s)";
            await DelayAbortableAsync(4500, ct);
        }
    }

    private void OnUiTick(object? sender, EventArgs e)
    {
        _lblCounter.Text = $"Vezes Pescadas: {_fishingSuccessCount}";
        _lblBaitStatus.Text = _useBaitEnabled ? "ISCAS ON" : "ISCAS OFF";
        _lblBaitStatus.BackColor = _useBaitEnabled ? Color.LightGreen : Color.LightGray;
        _lblOnOff.Text = _isRunning ? "ON" : "OFF";
        _lblOnOff.ForeColor = _isRunning ? Color.Green : Color.Red;
        _lblStatus.Text = _isRunning ? _botStatus : "PARADO";

        if ((DateTime.UtcNow - _lastHotkeyTime).TotalMilliseconds < 300) return;

        if (IsKeyDown(Keys.F1)) { _lastHotkeyTime = DateTime.UtcNow; CaptureFishingSpot(); }
        else if (IsKeyDown(Keys.F2) && !_isRunning) { _lastHotkeyTime = DateTime.UtcNow; StartBot(); }
        else if (IsKeyDown(Keys.F3) && _isRunning) { _lastHotkeyTime = DateTime.UtcNow; StopBot(); }
        else if (IsKeyDown(Keys.F4))
        {
            _lastHotkeyTime = DateTime.UtcNow;
            _useBaitEnabled = !_useBaitEnabled;
            Log(_useBaitEnabled ? "[+] Sistema de Iscas ATIVADO." : "[-] Sistema de Iscas DESATIVADO.");
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _isRunning = false;
        SendMouseUp();
        _cts?.Cancel();
        lock (_templateLock)
        {
            foreach (var mat in _templateCache.Values) mat?.Dispose();
            _templateCache.Clear();
        }
        base.OnFormClosing(e);
    }

    private static bool IsKeyDown(Keys key) => (GetAsyncKeyState((int)key) & 0x8000) != 0;

    private static void MoveMouseSmooth(int x, int y, int durationMs)
    {
        var start = Cursor.Position;
        int steps = Math.Max(1, durationMs / 16);
        for (int i = 1; i <= steps; i++)
        {
            double t = (double)i / steps;
            SetCursorPos((int)(start.X + (x - start.X) * t), (int)(start.Y + (y - start.Y) * t));
            Thread.Sleep(16);
        }
    }

    private static void LeftClick() { SendMouseDown(); Thread.Sleep(40); SendMouseUp(); }
    private static void SendMouseDown() => mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, 0);
    private static void SendMouseUp() => mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, 0);

    private static void PressKey(Keys key)
    {
        byte vk = (byte)key;
        keybd_event(vk, 0, 0, 0);
        Thread.Sleep(40);
        keybd_event(vk, 0, KEYEVENTF_KEYUP, 0);
    }

    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);
    [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}