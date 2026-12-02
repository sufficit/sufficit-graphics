using System.Globalization;
using Sufficit.Graphics.WebGpu;

namespace Sufficit.Graphics.Viewer;

internal sealed partial class ViewerSession
{
    /// <summary>
    /// Applies the query's lighting, sky, debug view and fixed camera to a new renderer, then downloads <c>env=</c> (the
    /// caller loads the scene afterwards, as <see cref="WebGpuView"/> does after its <c>OnReady</c>).
    /// </summary>
    public async Task ApplyAsync(WebGpuRenderer renderer, HttpClient http)
    {
        if (Query.GetValueOrDefault("preset") == "fidelity") renderer.Lighting.UseFidelityPreset();
        renderer.Lighting.ToneMapping = Query.GetValueOrDefault("tonemap") switch
        {
            "none" => ToneMapping.None,
            "agx" => ToneMapping.AgX,
            "aces" => ToneMapping.Aces,
            "acesgamma22" => ToneMapping.AcesGamma22,
            _ => renderer.Lighting.ToneMapping
        };
        renderer.Lighting.ShowEnvironment = Query.GetValueOrDefault("skybox") == "1";
        // sky=noon|morning|sunset|dusk|night|<hours> (lat=, day=, haze=, moonphase=, stars=, adapt=0, skybg=0): the procedural
        // sky (C27); daycycle=<seconds per day> runs its clock in AdvanceAsync.
        renderer.Lighting.Sky = SkyQuery.Parse(key => Query.GetValueOrDefault(key));
        _dayLength = double.TryParse(Query.GetValueOrDefault("daycycle"), NumberStyles.Float, CultureInfo.InvariantCulture, out var day) ? day : 0;
        // bg=r,g,b: background colour in display space (0..1), used by fidelity captures to recover alpha.
        if (Query.GetValueOrDefault("bg")?.Split(',') is [var red, var green, var blue])
        {
            float Channel(string text) => float.Parse(text, CultureInfo.InvariantCulture);
            renderer.Lighting.Background = new System.Numerics.Vector3(Channel(red), Channel(green), Channel(blue));
        }
        if (float.TryParse(Query.GetValueOrDefault("ao"), CultureInfo.InvariantCulture, out var occlusion))
            renderer.Lighting.AmbientOcclusion = occlusion;
        // aoq=automatic|high|medium|low (AmbientOcclusionQuality).
        if (Enum.TryParse<AmbientOcclusionQuality>(Query.GetValueOrDefault("aoq"), true, out var occlusionQuality))
            renderer.Lighting.AmbientOcclusionQuality = occlusionQuality;
        // Cost experiments: shadows=0, tshadows=0 (transmissive), pshadows=, sshadows=, cascades=, sshadowsize=, pshadowsize=,
        // shadowcache=0, bloom=.
        var invariant = CultureInfo.InvariantCulture;
        if (Query.GetValueOrDefault("shadows") == "0") renderer.Lighting.Shadows = false;
        if (Query.GetValueOrDefault("tshadows") == "0") renderer.Lighting.TransmissiveShadows = false;
        if (int.TryParse(Query.GetValueOrDefault("pshadows"), out var pointShadows)) renderer.Lighting.PointShadows = pointShadows;
        if (int.TryParse(Query.GetValueOrDefault("sshadows"), out var spotShadows)) renderer.Lighting.SpotShadows = spotShadows;
        if (int.TryParse(Query.GetValueOrDefault("cascades"), out var cascades)) renderer.Lighting.ShadowCascades = cascades;
        if (int.TryParse(Query.GetValueOrDefault("sshadowsize"), out var spotMapSize)) renderer.Lighting.SpotShadowMapSize = spotMapSize;
        if (int.TryParse(Query.GetValueOrDefault("pshadowsize"), out var pointMapSize)) renderer.Lighting.PointShadowMapSize = pointMapSize;
        if (int.TryParse(Query.GetValueOrDefault("maxlights"), out var lightsPerPixel)) renderer.Lighting.MaxLightsPerPixel = lightsPerPixel;
        // shadowcache=0: draw every shadow map every frame (SceneLighting.ShadowMapCaching, C25).
        if (Query.GetValueOrDefault("shadowcache") == "0") renderer.Lighting.ShadowMapCaching = false;
        if (float.TryParse(Query.GetValueOrDefault("bloom"), invariant, out var bloom)) renderer.Lighting.Bloom = bloom;
        // debug=<DebugView name>, case-insensitive (basecolor, roughness, shadingnormal, uv0, shadowcascades, lightclusters, ...).
        if (Enum.TryParse<DebugView>(Query.GetValueOrDefault("debug"), ignoreCase: true, out var debugView)) renderer.Lighting.DebugView = debugView;
        if (float.TryParse(Query.GetValueOrDefault("envint"), CultureInfo.InvariantCulture, out var environmentIntensity))
            renderer.Lighting.EnvironmentIntensity = environmentIntensity;
        if (float.TryParse(Query.GetValueOrDefault("exposure"), CultureInfo.InvariantCulture, out var exposure))
            renderer.Lighting.Exposure = exposure;
        if (float.TryParse(Query.GetValueOrDefault("envrot"), CultureInfo.InvariantCulture, out var degrees))
            renderer.Lighting.EnvironmentRotation = degrees * MathF.PI / 180;
        // Fidelity-style camera: (0, 0, radius) looking at the origin with a vertical field of view in degrees.
        if (float.TryParse(Query.GetValueOrDefault("radius"), CultureInfo.InvariantCulture, out var radius))
        {
            var camera = renderer.Camera;
            float Axis(string key) => float.TryParse(Query.GetValueOrDefault(key), CultureInfo.InvariantCulture, out var value) ? value : 0;
            // A zero radius puts the eye on the target (MetalRoughSpheresNoTextures): keep a tiny radius so the view
            // direction stays defined, and a far plane that still reaches the scene around the eye. 1 mm was 10% of that
            // millimetre-scale scene's distance and framed it smaller than every other renderer.
            radius = Math.Max(radius, 1e-6f);
            (camera.Target, camera.Radius, camera.Alpha, camera.Beta) = (new System.Numerics.Vector3(Axis("tx"), Axis("ty"), Axis("tz")), radius, MathF.PI / 2, MathF.PI / 2);
            (camera.Near, camera.Far, camera.MinRadius, camera.MaxRadius) = (radius * .01f, Math.Max(radius * 100, 100), radius * .05f, radius * 40);
            if (float.TryParse(Query.GetValueOrDefault("fov"), CultureInfo.InvariantCulture, out var fov)) camera.FieldOfView = fov * MathF.PI / 180;
            // elev: degrees above the horizon; azim: degrees around +Y from +Z.
            if (float.TryParse(Query.GetValueOrDefault("elev"), CultureInfo.InvariantCulture, out var elevation)) camera.Beta = MathF.PI / 2 - elevation * MathF.PI / 180;
            if (float.TryParse(Query.GetValueOrDefault("azim"), CultureInfo.InvariantCulture, out var azimuth)) camera.Alpha = MathF.PI / 2 - azimuth * MathF.PI / 180;
        }
        if (Query.GetValueOrDefault("env") is { Length: > 0 } env)
        {
            EnvironmentPending = true;
            if (env == "none") renderer.Lighting.Environment = null;
            else
            {
                try
                {
                    var map = Sufficit.Graphics.Assets.EnvironmentMap.FromRadianceHdr(await http.GetByteArrayAsync(env));
                    if (Query.GetValueOrDefault("envflip") == "1")
                    {
                        // Diagnostic: mirror longitudes to compare equirectangular conventions.
                        var rgb = (float[])map.Rgb.Clone();
                        for (var y = 0; y < map.Height; y++)
                            for (var x = 0; x < map.Width; x++)
                                for (var c = 0; c < 3; c++) rgb[(y * map.Width + x) * 3 + c] = map.Rgb[(y * map.Width + map.Width - 1 - x) * 3 + c];
                        map = new Sufficit.Graphics.Assets.EnvironmentMap(map.Width, map.Height, rgb);
                    }
                    renderer.Lighting.Environment = map;
                }
                catch (Exception e) { Error = $"Could not load environment {env}: {e.Message}"; }
            }
            EnvironmentPending = false;
        }
    }
}
