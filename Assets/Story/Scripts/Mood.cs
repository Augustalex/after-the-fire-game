using UnityEngine;
using UnityEngine.Rendering;

/// The light, the fog and the falling snow. They follow the story.
public class Mood : MonoBehaviour
{
    public enum Kind
    {
        /// The pink haze after the fires, as in the original game.
        Smoke,
        /// A clearer evening once the islands are recovering.
        Clear,
        Frost,
        Spring,
        Night
    }

    private struct Look
    {
        public Color Fog, Light, Ambient;
        public float Density, Intensity, Snowfall;
    }

    private const string MinimapCamera = "MinimapCamera";
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    private Light _sun;
    private Material _sky;
    private ParticleSystem _snowfall;
    private Look _from, _to, _now;
    private float _progress = 1f;
    private float _duration = 1f;

    /// A plain square that takes its colour from the particle.
    public Material Flake { get; private set; }

    public Kind Current { get; private set; } = Kind.Smoke;

    private static Look Get(Kind kind) => kind switch
    {
        Kind.Clear => new Look
        {
            Fog = new Color(1f, .87f, .8f), Density = .015f, Light = new Color(1f, .95f, .88f), Intensity = .65f,
            Ambient = new Color(.4f, .37f, .41f)
        },
        Kind.Frost => new Look
        {
            Fog = new Color(.62f, .74f, .9f), Density = .034f, Light = new Color(.7f, .82f, 1f), Intensity = .42f,
            Ambient = new Color(.32f, .38f, .52f), Snowfall = 1f
        },
        Kind.Spring => new Look
        {
            Fog = new Color(.8f, .93f, .96f), Density = .009f, Light = new Color(1f, .96f, .84f), Intensity = .72f,
            Ambient = new Color(.4f, .43f, .4f)
        },
        Kind.Night => new Look
        {
            Fog = new Color(.22f, .2f, .4f), Density = .012f, Light = new Color(.6f, .65f, 1f), Intensity = .4f,
            Ambient = new Color(.32f, .32f, .52f)
        },
        _ => new Look
        {
            Fog = new Color(1f, .8254717f, .88258386f), Density = .022f, Light = new Color(.92f, .948f, .991f),
            Intensity = .6f, Ambient = new Color(.35f, .34f, .39f)
        }
    };

    public void Build(Material flake)
    {
        Flake = flake;
        foreach (var light in FindObjectsByType<Light>())
            if (light.type == LightType.Directional)
                _sun = light;
        foreach (var renderer in FindObjectsByType<MeshRenderer>())
            if (renderer.name == "InvertCube")
                _sky = renderer.material;
        _snowfall = CreateSnowfall(flake);
        _now = _from = _to = Get(Kind.Smoke);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        Apply();
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += ClearMinimap;
        RenderPipelineManager.endCameraRendering += RestoreFog;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= ClearMinimap;
        RenderPipelineManager.endCameraRendering -= RestoreFog;
    }

    /// The minimap looks down from so high up that the fog would hide everything.
    private static void ClearMinimap(ScriptableRenderContext context, Camera camera)
    {
        if (camera.name == MinimapCamera) RenderSettings.fog = false;
    }

    private static void RestoreFog(ScriptableRenderContext context, Camera camera)
    {
        if (camera.name == MinimapCamera) RenderSettings.fog = true;
    }

    public void Set(Kind kind, float seconds = 6f)
    {
        Current = kind;
        _from = _now;
        _to = Get(kind);
        _progress = 0f;
        _duration = Story.Instance.Restoring ? .01f : seconds;
    }

    private void Update()
    {
        if (_snowfall && Camera.main) _snowfall.transform.position = Camera.main.transform.position + Vector3.up * 12f;
        if (_progress >= 1f) return;
        _progress = Mathf.Min(1f, _progress + Time.deltaTime / _duration);
        var t = Mathf.SmoothStep(0f, 1f, _progress);
        _now = new Look
        {
            Fog = Color.Lerp(_from.Fog, _to.Fog, t), Light = Color.Lerp(_from.Light, _to.Light, t),
            Ambient = Color.Lerp(_from.Ambient, _to.Ambient, t), Density = Mathf.Lerp(_from.Density, _to.Density, t),
            Intensity = Mathf.Lerp(_from.Intensity, _to.Intensity, t), Snowfall = Mathf.Lerp(_from.Snowfall, _to.Snowfall, t)
        };
        Apply();
    }

    private void Apply()
    {
        RenderSettings.fogColor = _now.Fog;
        RenderSettings.fogDensity = _now.Density;
        RenderSettings.ambientSkyColor = _now.Ambient;
        RenderSettings.ambientEquatorColor = _now.Ambient * .85f;
        RenderSettings.ambientGroundColor = _now.Ambient * .6f;
        if (_sky) _sky.SetColor(BaseColor, _now.Fog);
        if (_sun)
        {
            _sun.color = _now.Light;
            _sun.intensity = _now.Intensity;
        }

        if (!_snowfall) return;
        var emission = _snowfall.emission;
        emission.rateOverTime = _now.Snowfall * 500f;
    }

    private ParticleSystem CreateSnowfall(Material flake)
    {
        var particles = new GameObject("Snowfall").AddComponent<ParticleSystem>();
        particles.transform.SetParent(transform);
        particles.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var main = particles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = 5f;
        main.startSpeed = 4f;
        main.startSize = new ParticleSystem.MinMaxCurve(.05f, .14f);
        main.maxParticles = 3000;
        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(50f, 50f, 1f);
        var wind = particles.velocityOverLifetime;
        wind.enabled = true;
        wind.space = ParticleSystemSimulationSpace.World;
        wind.x = new ParticleSystem.MinMaxCurve(-3f);
        wind.y = new ParticleSystem.MinMaxCurve(0f);
        wind.z = new ParticleSystem.MinMaxCurve(-1f);
        var renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = flake;
        return particles;
    }
}
