using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using PCL.UI.Controls.Skin;

namespace PCL.UI.Controls.Skin;

/// <summary>
/// Experimental GLES/OpenGL backend for the skin preview. The CPU backend remains
/// authoritative until this control reports a successfully created context.
/// </summary>
internal sealed class GlSkinPreviewControl : OpenGlControlBase
{
    private readonly SkinModelPreview _owner;
    private Gl? _gl;
    private uint _program;
    private int _aPos;
    private int _aUv;
    private int _uTex;
    private uint _vbo;
    private uint _skinTexture;
    private uint _capeTexture;
    private int _textureVersion = -1;
    private int _vertexCapacity;
    private float[] _vertices = [];
    private bool _failed;
    private bool _initialized;
    private bool _renderedAtLeastOnce;
    private bool _loggedDepth;

    public GlSkinPreviewControl(SkinModelPreview owner)
    {
        _owner = owner;
        IsVisible = true;
        IsHitTestVisible = false;
        SizeChanged += (_, _) => RequestNextFrameRendering();
    }

    public bool IsReady => _initialized && !_failed;
    public bool HasRenderedFrame => _renderedAtLeastOnce;
    public event Action<bool>? AvailabilityChanged;

    protected override void OnOpenGlInit(GlInterface gl)
    {
        try
        {
            _gl = new Gl(gl);
            if (!_gl.Load()) { Fail(); return; }
            if (!TryCompile(ShaderSource(true, false), ShaderSource(false, false)) &&
                !TryCompile(ShaderSource(true, true), ShaderSource(false, true)))
            {
                Fail();
                return;
            }
            _gl.GenBuffers(1, out _vbo);
            _gl.GenTextures(1, out _skinTexture);
            _gl.GenTextures(1, out _capeTexture);
            _initialized = true;
            _failed = false;
            IsVisible = true;
            PCL.Core.Logging.LogWrapper.Info("Skin", "GPU skin preview initialized");
            AvailabilityChanged?.Invoke(true);
            RequestNextFrameRendering();
        }
        catch
        {
            Fail();
        }
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        try
        {
            _gl?.DeleteProgram?.Invoke(_program);
            _gl?.DeleteTextures?.Invoke(1, out _skinTexture);
            _gl?.DeleteTextures?.Invoke(1, out _capeTexture);
            if (_vbo != 0) _gl?.DeleteBuffers?.Invoke(1, ref _vbo);
        }
        catch { }
        _initialized = false;
        IsVisible = false;
        AvailabilityChanged?.Invoke(false);
    }

    protected override void OnOpenGlLost()
    {
        _initialized = false;
        _failed = true;
        IsVisible = false;
        AvailabilityChanged?.Invoke(false);
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        if (_failed || !_initialized || _gl is null) return;
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var width = Math.Max(1, (int)(Bounds.Width * scale));
        var height = Math.Max(1, (int)(Bounds.Height * scale));
        _gl.Viewport(0, 0, width, height);
        _gl.ClearColor(0, 0, 0, 0);
        _gl.Clear(0x4100); // color + depth
        if (!_loggedDepth)
        {
            _loggedDepth = true;
            var depthBits = -1;
            _gl.GetIntegerv?.Invoke(0x0D56, out depthBits);
            PCL.Core.Logging.LogWrapper.Info("Skin", $"GPU depth bits={depthBits}");
        }
        _owner.TryGetRenderTexture(out var skin, out var skinW, out var skinH, out var skinVersion,
            out var cape, out var capeW, out var capeH);
        if (skin is null || skin.Length == 0 || skinW <= 0 || skinH <= 0) return;
        if (skinVersion != _textureVersion)
        {
            UploadTexture(_skinTexture, skin, skinW, skinH);
            if (cape is not null && cape.Length > 0 && capeW > 0 && capeH > 0)
                UploadTexture(_capeTexture, cape, capeW, capeH);
            _textureVersion = skinVersion;
        }
        _gl.Enable(0x0B71); // depth test
        _gl.DepthFunc(0x0203); // LEQUAL
        _gl.Enable(0x0BE2); // blend
        _gl.BlendFunc(1, 0x0303); // ONE, ONE_MINUS_SRC_ALPHA (premultiplied)
        _gl.UseProgram(_program);
        _gl.ActiveTexture(0x84C0);
        _gl.BindTexture(0x0DE1, _skinTexture);
        _gl.Uniform1i(_uTex, 0);
        BuildVertices(width, height);
        if (_vertices.Length == 0)
        {
            PCL.Core.Logging.LogWrapper.Warn("Skin", "GPU skin preview has no vertices");
            _renderedAtLeastOnce = false;
            return;
        }

        _gl.BindBuffer(0x8892, _vbo);
        var bytes = _vertices.Length * sizeof(float);
        var handle = GCHandle.Alloc(_vertices, GCHandleType.Pinned);
        try { _gl.BufferData(0x8892, bytes, handle.AddrOfPinnedObject(), 0x88E8); }
        finally { handle.Free(); }
        _gl.EnableVertexAttribArray((uint)_aPos);
        _gl.VertexAttribPointer((uint)_aPos, 3, 0x1406, 0, 20, IntPtr.Zero);
        _gl.EnableVertexAttribArray((uint)_aUv);
        _gl.VertexAttribPointer((uint)_aUv, 2, 0x1406, 0, 20, (IntPtr)12);
        _gl.DrawArrays(0x0004, 0, _vertices.Length / 5);
        _renderedAtLeastOnce = true;
        if (_owner.WalkAnimation) RequestNextFrameRendering();
    }

    private void BuildVertices(int width, int height)
    {
        _owner.TryGetGeometry(out var faces, out var yaw, out var pitch, out var zoom, out var panX, out var panY);
        if (faces is null) return;
        if (_vertices.Length < faces.Count * 30) _vertices = new float[faces.Count * 30];
        var index = 0;
        var radians = pitch * Math.PI / 180;
        var pitchCos = Math.Cos(radians);
        var pitchSin = Math.Sin(radians);
        var modelScale = Math.Min(width / 25d, height / 37d) * zoom;
        var walk = _owner.WalkAnimation;
        var phase = Environment.TickCount64 / 1000.0 * 6.0;
        var draws = new List<(SkinModelGeometry.Face Face, (float X, float Y, float Z) P0,
            (float X, float Y, float Z) P1, (float X, float Y, float Z) P2,
            (float X, float Y, float Z) P3, double Depth)>(faces.Count);
        foreach (var face in faces)
        {
            if (!walk && !face.Overlay && !face.Cape)
            {
                var normal = SkinModelGeometry.Rotate(face.Normal, yaw);
                if (normal.Z * pitchCos + normal.Y * pitchSin >= -1e-8) continue;
            }
            var origin = Pose(face.Origin, face.Part, walk, phase);
            var across = Pose(face.Origin + face.Across, face.Part, walk, phase);
            var down = Pose(face.Origin + face.Down, face.Part, walk, phase);
            var corner = Pose(face.Origin + face.Across + face.Down, face.Part, walk, phase);
            var center = Pose(face.Center, face.Part, walk, phase);
            var p0 = Project(origin, yaw, pitchCos, pitchSin, width, height, modelScale, panX, panY);
            var p1 = Project(across, yaw, pitchCos, pitchSin, width, height, modelScale, panX, panY);
            var p2 = Project(down, yaw, pitchCos, pitchSin, width, height, modelScale, panX, panY);
            var p3 = Project(corner, yaw, pitchCos, pitchSin, width, height, modelScale, panX, panY);
            var centerPoint = Project(center, yaw, pitchCos, pitchSin, width, height, modelScale, panX, panY);
            draws.Add((face, p0, p1, p2, p3, (double)centerPoint.Z));
        }
        draws = draws.OrderByDescending(draw => draw.Depth).ToList();
        foreach (var draw in draws)
        {
            var face = draw.Face;
            var u0 = face.Texture.X / 64d;
            var u1 = face.Texture.Right / 64d;
            var v0 = face.Texture.Y / 64d;
            var v1 = face.Texture.Bottom / 64d;
            Add(draw.P0, u0, v0); Add(draw.P1, u1, v0); Add(draw.P2, u0, v1);
            Add(draw.P1, u1, v0); Add(draw.P3, u1, v1); Add(draw.P2, u0, v1);
            void Add((float X, float Y, float Z) p, double u, double v)
            {
                _vertices[index++] = p.X; _vertices[index++] = p.Y; _vertices[index++] = p.Z;
                _vertices[index++] = (float)u; _vertices[index++] = (float)v;
            }
        }
        if (index < _vertices.Length) Array.Resize(ref _vertices, index);
    }

    private static SkinModelGeometry.Vertex Pose(SkinModelGeometry.Vertex vertex, string part,
        bool walk, double phase)
    {
        if (!walk) return vertex;
        var angle = 0d;
        var pivotY = 0d;
        switch (part)
        {
            case "RightArm":
            case "RightSleeve": angle = Math.Sin(phase) * 0.65; pivotY = 8; break;
            case "LeftArm":
            case "LeftSleeve": angle = -Math.Sin(phase) * 0.65; pivotY = 8; break;
            case "RightLeg":
            case "RightPants": angle = -Math.Sin(phase) * 0.55; pivotY = 20; break;
            case "LeftLeg":
            case "LeftPants": angle = Math.Sin(phase) * 0.55; pivotY = 20; break;
            case "Head":
            case "Hat":
            case "Body":
            case "Jacket":
            case "Cape":
                return new SkinModelGeometry.Vertex(vertex.X,
                    vertex.Y + Math.Abs(Math.Sin(phase)) * 0.35, vertex.Z);
            default: return vertex;
        }
        var y = vertex.Y - pivotY;
        return new SkinModelGeometry.Vertex(vertex.X,
            pivotY + y * Math.Cos(angle) - vertex.Z * Math.Sin(angle),
            y * Math.Sin(angle) + vertex.Z * Math.Cos(angle));
    }

    private static SkinModelGeometry.Vertex PoseNormal(SkinModelGeometry.Vertex normal, string part,
        bool walk, double phase)
    {
        if (!walk) return normal;
        var angle = 0d;
        switch (part)
        {
            case "RightArm":
            case "RightSleeve": angle = Math.Sin(phase) * 0.65; break;
            case "LeftArm":
            case "LeftSleeve": angle = -Math.Sin(phase) * 0.65; break;
            case "RightLeg":
            case "RightPants": angle = -Math.Sin(phase) * 0.55; break;
            case "LeftLeg":
            case "LeftPants": angle = Math.Sin(phase) * 0.55; break;
            default: return normal;
        }
        return new SkinModelGeometry.Vertex(normal.X,
            normal.Y * Math.Cos(angle) - normal.Z * Math.Sin(angle),
            normal.Y * Math.Sin(angle) + normal.Z * Math.Cos(angle));
    }

    private static (float X, float Y, float Z) Project(SkinModelGeometry.Vertex vertex,
        double yaw, double pitchCos, double pitchSin, int width, int height, double scale, double panX, double panY)
    {
        var rotated = SkinModelGeometry.Rotate(vertex, yaw);
        var x = width / 2d + rotated.X * scale + panX;
        var y = height / 2d + ((rotated.Y - 16) * pitchCos - rotated.Z * pitchSin) * scale + panY;
        var z = rotated.Z * pitchCos + (rotated.Y - 16) * pitchSin;
        return ((float)(2 * x / width - 1), (float)(1 - 2 * y / height), (float)(z * 0.01));
    }

    private void UploadTexture(uint texture, uint[] pixels, int width, int height)
    {
        var rgba = new byte[pixels.Length * 4];
        for (var i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            rgba[i * 4] = (byte)(p >> 16);
            rgba[i * 4 + 1] = (byte)(p >> 8);
            rgba[i * 4 + 2] = (byte)p;
            rgba[i * 4 + 3] = (byte)(p >> 24);
        }
        _gl!.BindTexture(0x0DE1, texture);
        _gl.TexParameteri(0x0DE1, 0x2801, 0x2600); // GL_NEAREST
        _gl.TexParameteri(0x0DE1, 0x2800, 0x2600);
        _gl.TexParameteri(0x0DE1, 0x2802, 0x812F); // GL_CLAMP_TO_EDGE
        _gl.TexParameteri(0x0DE1, 0x2803, 0x812F);
        var handle = GCHandle.Alloc(rgba, GCHandleType.Pinned);
        try { _gl.TexImage2D(0x0DE1, 0, 0x1908, width, height, 0, 0x1908, 0x1401, handle.AddrOfPinnedObject()); }
        finally { handle.Free(); }
    }

    private bool TryCompile(string vertex, string fragment)
    {
        var vs = _gl!.CreateShader(0x8B31);
        var fs = _gl.CreateShader(0x8B30);
        if (!Compile(vs, vertex) || !Compile(fs, fragment)) return false;
        _program = _gl.CreateProgram();
        _gl.AttachShader(_program, vs);
        _gl.AttachShader(_program, fs);
        _gl.LinkProgram(_program);
        _gl.GetProgramiv(_program, 0x8B82, out var linked);
        if (linked == 0) return false;
        _aPos = _gl.GetAttribLocation(_program, "aPos");
        _aUv = _gl.GetAttribLocation(_program, "aUv");
        _uTex = _gl.GetUniformLocation(_program, "uTex");
        return _aPos >= 0 && _aUv >= 0 && _uTex >= 0;
    }

    private bool Compile(uint shader, string source)
    {
        var bytes = Encoding.UTF8.GetBytes(source + "\0");
        var text = Marshal.AllocHGlobal(bytes.Length);
        var array = Marshal.AllocHGlobal(IntPtr.Size);
        var length = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.Copy(bytes, 0, text, bytes.Length);
            Marshal.WriteIntPtr(array, text);
            Marshal.WriteInt32(length, bytes.Length - 1);
            _gl!.ShaderSource(shader, 1, array, length);
            _gl.CompileShader(shader);
            _gl.GetShaderiv(shader, 0x8B81, out var compiled);
            return compiled != 0;
        }
        finally
        {
            Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(array); Marshal.FreeHGlobal(length);
        }
    }

    private static string ShaderSource(bool vertex, bool es) => es
        ? vertex
            ? "#version 100\nattribute vec3 aPos; attribute vec2 aUv; varying vec2 vUv; void main(){ gl_Position=vec4(aPos,1.0); vUv=aUv; }"
            : "#version 100\nprecision mediump float; uniform sampler2D uTex; varying vec2 vUv; void main(){ vec4 c=texture2D(uTex,vUv); if(c.a<0.05) discard; gl_FragColor=vec4(c.rgb*c.a,c.a); }"
        : vertex
            ? "#version 120\nattribute vec3 aPos; attribute vec2 aUv; varying vec2 vUv; void main(){ gl_Position=vec4(aPos,1.0); vUv=aUv; }"
            : "#version 120\nuniform sampler2D uTex; varying vec2 vUv; void main(){ vec4 c=texture2D(uTex,vUv); if(c.a<0.05) discard; gl_FragColor=vec4(c.rgb*c.a,c.a); }";

    private void Fail()
    {
        PCL.Core.Logging.LogWrapper.Warn("Skin", "GPU skin preview unavailable, falling back to CPU");
        _failed = true;
        _initialized = false;
        IsVisible = false;
        AvailabilityChanged?.Invoke(false);
    }

    private sealed class Gl
    {
        private readonly GlInterface _gl;
        public delegate void VoidVoid();
        public delegate void GenOne(out uint value);
        public delegate void DeleteOne(ref uint value);
        public delegate void GenMany(int count, out uint value);
        public delegate void DeleteMany(int count, out uint value);
        public delegate void ViewportDelegate(int x, int y, int w, int h);
        public delegate void ClearColorDelegate(float r, float g, float b, float a);
        public delegate void ClearDelegate(uint mask);
        public delegate void EnableDelegate(uint cap);
        public delegate void DepthFuncDelegate(uint func);
        public delegate void BlendFuncDelegate(uint src, uint dst);
        public delegate uint CreateShaderDelegate(uint type);
        public delegate void ShaderSourceDelegate(uint shader, int count, IntPtr strings, IntPtr lengths);
        public delegate void CompileShaderDelegate(uint shader);
        public delegate void GetShaderivDelegate(uint shader, uint pname, out int value);
        public delegate uint CreateProgramDelegate();
        public delegate void AttachShaderDelegate(uint program, uint shader);
        public delegate void LinkProgramDelegate(uint program);
        public delegate void GetProgramivDelegate(uint program, uint pname, out int value);
        public delegate int GetAttribLocationDelegate(uint program, string name);
        public delegate int GetUniformLocationDelegate(uint program, string name);
        public delegate void UseProgramDelegate(uint program);
        public delegate void GenBuffersDelegate(int count, out uint buffer);
        public delegate void BindBufferDelegate(uint target, uint buffer);
        public delegate void BufferDataDelegate(uint target, int size, IntPtr data, uint usage);
        public delegate void GenTexturesDelegate(int count, out uint texture);
        public delegate void BindTextureDelegate(uint target, uint texture);
        public delegate void TexParameteriDelegate(uint target, uint pname, int value);
        public delegate void TexImage2DDelegate(uint target, int level, int internalFormat, int width, int height,
            int border, uint format, uint type, IntPtr pixels);
        public delegate void ActiveTextureDelegate(uint texture);
        public delegate void Uniform1iDelegate(int location, int value);
        public delegate void EnableVertexAttribArrayDelegate(uint index);
        public delegate void VertexAttribPointerDelegate(uint index, int size, uint type, byte normalized, int stride, IntPtr pointer);
        public delegate void DrawArraysDelegate(uint mode, int first, int count);
        public delegate void GetIntegervDelegate(uint pname, out int value);
        public delegate void DeleteProgramDelegate(uint program);
        public delegate void DeleteTexturesDelegate(int count, out uint texture);
        public delegate void DeleteBuffersDelegate(int count, ref uint buffer);

        public GenBuffersDelegate GenBuffers = null!;
        public BindBufferDelegate BindBuffer = null!;
        public BufferDataDelegate BufferData = null!;
        public GenTexturesDelegate GenTextures = null!;
        public BindTextureDelegate BindTexture = null!;
        public TexParameteriDelegate TexParameteri = null!;
        public TexImage2DDelegate TexImage2D = null!;
        public ActiveTextureDelegate ActiveTexture = null!;
        public Uniform1iDelegate Uniform1i = null!;
        public EnableVertexAttribArrayDelegate EnableVertexAttribArray = null!;
        public VertexAttribPointerDelegate VertexAttribPointer = null!;
        public DrawArraysDelegate DrawArrays = null!;
        public GetIntegervDelegate? GetIntegerv;
        public ViewportDelegate Viewport = null!;
        public ClearColorDelegate ClearColor = null!;
        public ClearDelegate Clear = null!;
        public EnableDelegate Enable = null!;
        public DepthFuncDelegate DepthFunc = null!;
        public BlendFuncDelegate BlendFunc = null!;
        public CreateShaderDelegate CreateShader = null!;
        public ShaderSourceDelegate ShaderSource = null!;
        public CompileShaderDelegate CompileShader = null!;
        public GetShaderivDelegate GetShaderiv = null!;
        public CreateProgramDelegate CreateProgram = null!;
        public AttachShaderDelegate AttachShader = null!;
        public LinkProgramDelegate LinkProgram = null!;
        public GetProgramivDelegate GetProgramiv = null!;
        public GetAttribLocationDelegate GetAttribLocation = null!;
        public GetUniformLocationDelegate GetUniformLocation = null!;
        public UseProgramDelegate UseProgram = null!;
        public DeleteProgramDelegate? DeleteProgram;
        public DeleteTexturesDelegate? DeleteTextures;
        public DeleteBuffersDelegate? DeleteBuffers;

        public Gl(GlInterface gl) => _gl = gl;

        public bool Load()
        {
            bool Try<T>(string name, out T value) where T : Delegate
            {
                value = null!;
                var ptr = _gl.GetProcAddress(name);
                if (ptr == IntPtr.Zero) return false;
                value = Marshal.GetDelegateForFunctionPointer<T>(ptr);
                return true;
            }
            T? Optional<T>(string name) where T : Delegate
            {
                var ptr = _gl.GetProcAddress(name);
                return ptr == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(ptr);
            }
            var loaded = Try("glViewport", out Viewport) && Try("glClearColor", out ClearColor) &&
                Try("glClear", out Clear) && Try("glEnable", out Enable) &&
                Try("glDepthFunc", out DepthFunc) && Try("glBlendFunc", out BlendFunc) &&
                Try("glCreateShader", out CreateShader) && Try("glShaderSource", out ShaderSource) &&
                Try("glCompileShader", out CompileShader) && Try("glGetShaderiv", out GetShaderiv) &&
                Try("glCreateProgram", out CreateProgram) && Try("glAttachShader", out AttachShader) &&
                Try("glLinkProgram", out LinkProgram) && Try("glGetProgramiv", out GetProgramiv) &&
                Try("glGetAttribLocation", out GetAttribLocation) && Try("glGetUniformLocation", out GetUniformLocation) &&
                Try("glUseProgram", out UseProgram) && Try("glGenBuffers", out GenBuffers) &&
                Try("glBindBuffer", out BindBuffer) && Try("glBufferData", out BufferData) &&
                Try("glGenTextures", out GenTextures) && Try("glBindTexture", out BindTexture) &&
                Try("glTexParameteri", out TexParameteri) && Try("glTexImage2D", out TexImage2D) &&
                Try("glActiveTexture", out ActiveTexture) && Try("glUniform1i", out Uniform1i) &&
                Try("glEnableVertexAttribArray", out EnableVertexAttribArray) &&
                Try("glVertexAttribPointer", out VertexAttribPointer) && Try("glDrawArrays", out DrawArrays);
            GetIntegerv = Optional<GetIntegervDelegate>("glGetIntegerv");
            DeleteProgram = Optional<DeleteProgramDelegate>("glDeleteProgram");
            DeleteTextures = Optional<DeleteTexturesDelegate>("glDeleteTextures");
            DeleteBuffers = Optional<DeleteBuffersDelegate>("glDeleteBuffers");
            return loaded;
        }
    }
}
