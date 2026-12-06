using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class LabVerification : MonoBehaviour
{
    private string output;
    private int failures;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartVerification()
    {
        string[] args = Environment.GetCommandLineArgs();
        int flag = Array.IndexOf(args, "-verify-lab");
        if (flag < 0 || flag + 1 >= args.Length)
            return;
        var runner = new GameObject("Lab Verification").AddComponent<LabVerification>();
        DontDestroyOnLoad(runner.gameObject);
        runner.output = Path.GetFullPath(args[flag + 1]);
        Directory.CreateDirectory(runner.output);
        Application.runInBackground = true;
        Application.targetFrameRate = 60;
        runner.StartCoroutine(runner.Run());
    }

    private IEnumerator Run()
    {
        File.WriteAllText(ReportPath, "");
        var lab = FindFirstObjectByType<LabScene>();
        if (lab)
        {
            yield return Concrete(lab);
            yield return SceneManager.LoadSceneAsync("02_Deflection");
            yield return Deflection(FindFirstObjectByType<LabScene>());
            yield return SceneManager.LoadSceneAsync("03_Secondary");
            yield return Secondary(FindFirstObjectByType<LabScene>());
            yield return SceneManager.LoadSceneAsync("01_Concrete");
            lab = FindFirstObjectByType<LabScene>();
            Check("Reload waits for start at 1×", !lab.Controls.HasStarted && lab.Controls.IsPaused &&
                Mathf.Approximately(lab.Controls.SimulationSpeed,1) && Time.timeScale == 0f, $"timeScale={Time.timeScale}");
            lab.Controls.ResumeSimulation();
            yield return Interactions(lab);
            yield return InverseSquare(lab);
        }
        else
        {
            yield return Beam();
        }

        Write($"RESULT failures={failures}");
        Application.Quit(failures == 0 ? 0 : 1);
    }

    private IEnumerator Beam()
    {
        var render = FindFirstObjectByType<ParticleInstanceRenderer>();
        var manager = FindFirstObjectByType<SimulationManager>();
        var sensors = FindObjectsByType<Dosimeter>(FindObjectsSortMode.None).OrderBy(sensor => sensor.transform.position.x).ToArray();
        var view = sensors[0].GetComponent<DosimeterLiquidView>();
        var side = sensors[1].GetComponent<DosimeterLiquidView>();
        Renderer FrontBulb(Dosimeter sensor) => sensor.transform.Find("Bulb").GetComponent<Renderer>();
        Color BulbColor(Dosimeter sensor)
        {
            var block = new MaterialPropertyBlock();
            FrontBulb(sensor).GetPropertyBlock(block,0);
            return block.GetColor("_BaseColor");
        }
        var initial = BulbColor(sensors[1]);
        yield return new WaitForSecondsRealtime(3.5f);
        yield return new WaitForEndOfFrame();
        Check("Beam dose isolated", sensors[0].Dose > 20 && sensors[1].Dose == 0 && view.enabled && side.enabled && BulbColor(sensors[0]) != initial && BulbColor(sensors[1]) == initial,
            $"{sensors[0].Dose}, {sensors[1].Dose}");
        Check("Beam instancing", render.SubmittedCount > 0 && render.SubmittedCount == manager.ActiveParticleCount,
            $"{render.SubmittedCount}/{manager.ActiveParticleCount}");
        yield return Capture("00_beam");
        manager.PauseSimulation();
        manager.ResetSimulation();
        yield return new WaitForSecondsRealtime(.35f);
        Check("Beam reset while paused", sensors.All(sensor => sensor.Dose == 0 && BulbColor(sensor) == initial) && render.SubmittedCount == 0,
            $"dose={sensors[0].Dose}, rendered={render.SubmittedCount}");
        yield return Capture("00_beam_reset");
    }

    private IEnumerator Concrete(LabScene lab)
    {
        lab.Controls.SetSimulationSpeed(2);
        lab.Controls.ResumeSimulation();
        yield return new WaitForSecondsRealtime(2);
        int frameStart = Time.frameCount;
        double measurementStart = Time.realtimeSinceStartupAsDouble;
        yield return new WaitForSecondsRealtime(11);
        double fps = (Time.frameCount - frameStart) / (Time.realtimeSinceStartupAsDouble - measurementStart);
        Write($"INFO Concrete at 2×, average over 11 s: {fps:F1} FPS ({Screen.width}×{Screen.height})");
        yield return new WaitForEndOfFrame();
        VerifyRendering(lab);
        var numbers = new double[3];
        var captions = new string[3];
        for (int i=0;i<3;i++)
        {
            int before = Instrument<Dosimeter>(lab,$"До {i+1}").Dose;
            int after = Instrument<Dosimeter>(lab,$"После {i+1}").Dose;
            numbers[i] = before > 0 ? (double)after / before : 0;
            captions[i] = $"{after}/{before} ({numbers[i]:P1})";
        }
        Check("Concrete attenuation decreases as thickness rises", numbers[0] > numbers[1] && numbers[1] > numbers[2] && numbers[2] > .05 && numbers[0] < 1,
            string.Join("; ", captions));
        yield return Capture("01_concrete");
        lab.Controls.PauseSimulation();
        int count = lab.Controls.ActiveParticleCount;
        yield return new WaitForSecondsRealtime(.45f);
        Check("Pause freezes the count", count > 0 && count == lab.Controls.ActiveParticleCount, count.ToString());
        lab.Controls.ResetSimulation();
        yield return new WaitForSecondsRealtime(.35f);
        Check("Reset while paused", lab.Controls.ActiveParticleCount == 0 &&
            lab.Instruments.Select(item => item.Instrument).OfType<Dosimeter>().All(sensor => sensor.Dose == 0),
            $"particles={lab.Controls.ActiveParticleCount}");
    }

    private IEnumerator Deflection(LabScene lab)
    {
        Check("Deflection waits for start", Time.timeScale == 0f && !lab.Controls.HasStarted &&
            lab.Controls.IsPaused && lab.Controls.ActiveParticleCount == 0, $"timeScale={Time.timeScale}");
        var sensor = Instrument<Dosimeter>(lab,"Внутри коробки");
        var magnet = Instrument<MagneticField>(lab,"Магнит A");
        lab.Controls.SetSimulationSpeed(2);
        lab.Controls.ResumeSimulation();
        yield return new WaitForSecondsRealtime(4);
        Check("Deflection with A", sensor.Dose > 0, $"dose={sensor.Dose}");
        yield return Capture("02_magnet_on");
        magnet.SetStrength(0);
        lab.Controls.ResetSimulation();
        yield return new WaitForSecondsRealtime(4);
        Check("Deflection with A disabled", sensor.Dose == 0, $"dose={sensor.Dose}");
        yield return Capture("02_magnet_off");
    }

    private IEnumerator Secondary(LabScene lab)
    {
        var rod = Instrument<GraphiteRod>(lab,"Графитовый стержень");
        var gas = Instrument<GasSlowdown>(lab,"Газовый замедлитель");
        var side = Instrument<Dosimeter>(lab,"Боковая доза");
        var blocker = lab.Instruments.Single(item => item.name == "Экран перекрытия");
        lab.Controls.SetSimulationSpeed(2);
        lab.Controls.ResumeSimulation();
        yield return new WaitForSecondsRealtime(7);
        Check("Secondary source charges and reaches side detector", rod.IsActivated && rod.CurrentEmissionRate > 0 && side.Dose > 0,
            $"hits={rod.CurrentHits}, energy={rod.StoredEnergy}, pps={rod.CurrentEmissionRate}, dose={side.Dose}");
        yield return Capture("03_secondary");
        blocker.SetPosition(0,0);
        yield return new WaitForSecondsRealtime(15);
        Check("Blocker allows stored energy to drain", rod.StoredEnergy == 0 && !rod.IsActivated, $"energy={rod.StoredEnergy}");
        yield return Capture("03_secondary_blocked");
        blocker.SetPosition(0,-2.2f);
        yield return new WaitForSecondsRealtime(4);
        Check("Secondary source activates again", rod.IsActivated, $"hits={rod.CurrentHits}, energy={rod.StoredEnergy}");
        gas.SetResistance(5);
        lab.Controls.ResetSimulation();
        yield return new WaitForSecondsRealtime(5);
        Check("Strong gas stops primary beam before rod", rod.CurrentHits == 0 && rod.StoredEnergy == 0,
            $"hits={rod.CurrentHits}, energy={rod.StoredEnergy}");
        lab.Controls.PauseSimulation();
    }

    private IEnumerator Interactions(LabScene lab)
    {
        int startingCount = lab.Controls.ActiveObjectCount;
        lab.Interaction.BeginPlacement(LabDevice.Dosimeter);
        yield return null;
        Check("Placement preview stays out of physics", lab.Controls.ActiveObjectCount == startingCount,
            $"objects={lab.Controls.ActiveObjectCount}");
        lab.Interaction.CancelPlacement();
        lab.Interaction.ApplyRow(3,.5f,2,new Vector2(-4,1),0);
        lab.Interaction.ApplyRow(3,.42f,2.4f,new Vector2(-4,1),0);
        var row = lab.Equipment.GetComponentsInChildren<Dosimeter>().Where(item => item.name.StartsWith("Ряд")).ToArray();
        Check("Repeat row edits without duplication", row.Length == 3
            && row.All(item => Mathf.Approximately(item.Radius,.42f))
            && Mathf.Approximately(row.Max(item => item.transform.position.z) - row.Min(item => item.transform.position.z),4.8f),
            $"row={row.Length}, objects={lab.Controls.ActiveObjectCount}");
        lab.Interaction.ApplyRow(0,.42f,2.4f,new Vector2(-4,1),0);
        var selection = lab.Instruments.Single(item => item.name == "Бетон 2");
        lab.Interaction.Select(selection);
        yield return new WaitForSecondsRealtime(2.5f);
        yield return Capture("05_selection");
        var hud = FindFirstObjectByType<LabHud>();
        hud.ToggleUi();
        lab.Controls.ResetSimulation();
        yield return new WaitForSecondsRealtime(2);
        Check("Simulation runs while UI is hidden", !hud.InterfaceVisible && lab.Controls.ActiveParticleCount > 0,
            $"particles={lab.Controls.ActiveParticleCount}");
        yield return Capture("05_ui_hidden");
        hud.ToggleUi();
    }

    private IEnumerator InverseSquare(LabScene lab)
    {
        FindFirstObjectByType<LabHud>().ConfigureInverseSquare();
        var sensors = FindObjectsByType<Dosimeter>(FindObjectsSortMode.None)
            .OrderBy(item => item.transform.position.z).ToArray();
        var source = (Emitter)lab.Primary.Instrument;
        lab.Controls.SetSimulationSpeed(2);
        float end = Time.realtimeSinceStartup + 50;
        while (sensors[0].Dose < 1500 && Time.realtimeSinceStartup < end)
            yield return null;
        source.SetParticlesPerSecond(0);
        yield return new WaitForSecondsRealtime(2);
        double first = sensors[1].Dose > 0 ? (double)sensors[0].Dose / sensors[1].Dose : 0;
        double second = sensors[2].Dose > 0 ? (double)sensors[1].Dose / sensors[2].Dose : 0;
        Check("Inverse square at 2,4,8 units", first is > 2.8 and < 5.5 && second is > 2.8 and < 5.5 &&
            lab.Controls.ActiveParticleCount == 0, $"{sensors[0].Dose}, {sensors[1].Dose}, {sensors[2].Dose}; {first:F3}, {second:F3}");
        yield return Capture("04_inverse_square");
    }

    private void VerifyRendering(LabScene lab)
    {
        int rendered = lab.ParticleRender.SubmittedCount;
        int active = lab.Controls.ActiveParticleCount;
        Check("Instancing above batch boundary", rendered == active && rendered > 257, $"{rendered}/{active}");
    }

    private static T Instrument<T>(LabScene lab, string label) where T : PhysicalObject
        => (T)lab.Instruments.Single(item => item.name == label).Instrument;

    private IEnumerator Capture(string name)
    {
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(output,name + ".png"));
        yield return new WaitForSecondsRealtime(.4f);
    }

    private string ReportPath => Path.Combine(output,"verification.txt");

    private void Check(string label,bool success,string value)
    {
        if (!success)
            failures++;
        Write($"{(success ? "PASS" : "FAIL")} {label}: {value}");
    }

    private void Write(string message)
    {
        File.AppendAllText(ReportPath,message + Environment.NewLine);
        Debug.Log(message);
    }
}
