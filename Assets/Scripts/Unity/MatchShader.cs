using UnityEngine;

namespace Handball.Unity
{
    /// <summary>
    /// One shader for everything the match builds at runtime. Shader.Find only sees shaders that made it
    /// into the build: a project with no materials would ship none, every Shader.Find would return null,
    /// and the first Material(null) would throw before the camera even existed, which is a black screen.
    /// The material in Resources guarantees the shader is included, and it is used as the fallback.
    /// </summary>
    public static class MatchShader
    {
        private static Shader _cached;
        private static Material _template;

        public static Material Template
        {
            get
            {
                if (_template == null) _template = Resources.Load<Material>("MatchLit");
                return _template;
            }
        }

        public static Shader Lit
        {
            get
            {
                if (_cached != null) return _cached;
                _cached = Shader.Find("Universal Render Pipeline/Lit");
                if (_cached == null) _cached = Shader.Find("Standard");
                if (_cached == null) _cached = Shader.Find("Diffuse");
                if (_cached == null && Template != null) _cached = Template.shader;
                return _cached;
            }
        }

        public static Material New(Color color)
        {
            Material m = Template != null ? new Material(Template) : new Material(Lit);
            m.color = color;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            return m;
        }
    }
}
