using System;
using Addons.FmodGD.Interop;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Core;

/// <summary>
///     An interface that allows the setup and modification of geometry for occlusion.
/// </summary>
/// <remarks>
///     Wrapper around <see cref="Fmod.Geometry" />.
/// </remarks>
public class FmodGeometry : FmodResource
{
    private Fmod.Geometry _handle;

    /// <summary>
    ///     Creates the wrapper from an existing <see cref="Fmod.Geometry" /> handle.
    /// </summary>
    /// <param name="handle">
    ///     Underlying FMOD Geometry struct handle.
    /// </param>
    /// <param name="owner">
    ///     If true, this instance will release the native handle when disposed.
    /// </param>
    public FmodGeometry(Fmod.Geometry handle, bool owner = true)
    {
        _handle = handle;
        OwnsHandle = owner;
    }

    /// <summary>
    ///     Gets the underlying <see cref="Fmod.Geometry" /> struct.
    /// </summary>
    public Fmod.Geometry Native => _handle;

    public static implicit operator Fmod.Geometry(FmodGeometry? geometry)
    {
        geometry?.ThrowIfDisposed();
        return geometry?._handle ?? default;
    }

    /// <summary>
    ///     Frees a geometry object and releases its memory.
    /// </summary>
    protected override unsafe void ReleaseNative()
    {
        if (_handle.Handle == null) return;
        var result = _handle.Release();
        FmodException.ThrowIfFailed(result);
        _handle = default;
    }

    #region Polygons

    /// <summary>
    ///     Sets individual attributes for a polygon inside a geometry object.
    /// </summary>
    /// <param name="index">
    ///     Polygon index.
    /// </param>
    /// <param name="directOcclusion">
    ///     Occlusion factor of the polygon for the direct path where 0 represents no occlusion and 1 represents full
    ///     occlusion.
    /// </param>
    /// <param name="reverbOcclusion">
    ///     Occlusion factor of the polygon for the reverb path where 0 represents no occlusion and 1 represents full
    ///     occlusion.
    /// </param>
    /// <param name="doubleSided">
    ///     True: Polygon is double-sided. False: Polygon is single sided, and the winding of the polygon (which determines
    ///     the polygon's normal) determines which side of the polygon will cause occlusion.
    /// </param>
    /// <seealso cref="GetPolygonAttributes" />
    /// <seealso cref="NumPolygons" />
    public void SetPolygonAttributes(int index, float directOcclusion, float reverbOcclusion, bool doubleSided)
    {
        ThrowIfDisposed();
        var result = _handle.SetPolygonAttributes(index, directOcclusion, reverbOcclusion, doubleSided);
        FmodException.ThrowIfFailed(result);
    }

    /// <summary>
    ///     Retrieves the attributes for a polygon.
    /// </summary>
    /// <param name="index">
    ///     Polygon index.
    /// </param>
    /// <returns>
    ///     A tuple containing the direct occlusion factor, reverb occlusion factor, and double-sided flag.
    /// </returns>
    /// <seealso cref="SetPolygonAttributes" />
    /// <seealso cref="NumPolygons" />
    public (float DirectOcclusion, float ReverbOcclusion, bool DoubleSided) GetPolygonAttributes(int index)
    {
        ThrowIfDisposed();
        float direct;
        float reverb;
        bool doubleSided;
        unsafe
        {
            var result = _handle.GetPolygonAttributes(index, &direct, &reverb, &doubleSided);
            FmodException.ThrowIfFailed(result);
        }

        return (direct, reverb, doubleSided);
    }

    /// <summary>
    ///     Gets the number of vertices in a polygon.
    /// </summary>
    /// <param name="index">
    ///     Polygon index.
    /// </param>
    /// <returns>
    ///     Number of vertices.
    /// </returns>
    /// <seealso cref="NumPolygons" />
    public int GetPolygonNumVertices(int index)
    {
        ThrowIfDisposed();
        int count;
        unsafe
        {
            var result = _handle.GetPolygonNumVertices(index, &count);
            FmodException.ThrowIfFailed(result);
        }

        return count;
    }

    /// <summary>
    ///     Alters the position of a polygon's vertex inside a geometry object.
    /// </summary>
    /// <param name="index">
    ///     Polygon index.
    /// </param>
    /// <param name="vertexIndex">
    ///     Polygon vertex index.
    /// </param>
    /// <param name="vertex">
    ///     3D Position of the vertex.
    /// </param>
    /// <remarks>
    ///     <para>
    ///         Vertices are relative to the position of the object. See <see cref="Position" />.
    ///     </para>
    ///     <para>
    ///         There may be some significant overhead with this function as it may cause some reconfiguration of internal data
    ///         structures used to speed up sound-ray testing.
    ///     </para>
    ///     <para>
    ///         You may get better results if you want to modify your object by using <see cref="Position" />,
    ///         <see cref="Scale" /> and <see cref="Rotation" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="GetPolygonVertex" />
    /// <seealso cref="GetPolygonNumVertices" />
    /// <seealso cref="NumPolygons" />
    public void SetPolygonVertex(int index, int vertexIndex, in Fmod.Vector vertex)
    {
        ThrowIfDisposed();
        unsafe
        {
            fixed (Fmod.Vector* pVertex = &vertex)
            {
                var result = _handle.SetPolygonVertex(index, vertexIndex, pVertex);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    /// <summary>
    ///     Retrieves the position of a vertex.
    /// </summary>
    /// <param name="index">
    ///     Polygon index.
    /// </param>
    /// <param name="vertexIndex">
    ///     Polygon vertex index.
    /// </param>
    /// <returns>
    ///     3D Position of the vertex.
    /// </returns>
    /// <remarks>
    ///     Vertices are relative to the position of the object. See <see cref="Position" />.
    /// </remarks>
    /// <seealso cref="SetPolygonVertex" />
    /// <seealso cref="GetPolygonNumVertices" />
    /// <seealso cref="NumPolygons" />
    public Fmod.Vector GetPolygonVertex(int index, int vertexIndex)
    {
        ThrowIfDisposed();
        Fmod.Vector vertex;
        unsafe
        {
            var result = _handle.GetPolygonVertex(index, vertexIndex, &vertex);
            FmodException.ThrowIfFailed(result);
        }

        return vertex;
    }

    #endregion

    #region Object Spatialization

    /// <summary>
    ///     The 3D position of the object.
    /// </summary>
    /// <remarks>
    ///     Position is in world space.
    /// </remarks>
    /// <seealso cref="Rotation" />
    /// <seealso cref="Scale" />
    public Fmod.Vector Position
    {
        get => GetPosition();
        set => SetPosition(value);
    }

    /// <summary>
    ///     The 3D orientation of the object.
    /// </summary>
    /// <remarks>
    ///     Forwards orientation and upwards orientation vectors must be of unit length and perpendicular to each other.
    /// </remarks>
    /// <seealso cref="Position" />
    /// <seealso cref="Scale" />
    public (Fmod.Vector Forward, Fmod.Vector Up) Rotation
    {
        get => GetRotation();
        set => SetRotation(value.Forward, value.Up);
    }

    /// <summary>
    ///     The 3D scale of the object.
    /// </summary>
    /// <remarks>
    ///     An object can be scaled/warped in all 3 dimensions separately using this property without having to modify
    ///     polygon data.
    /// </remarks>
    /// <seealso cref="Position" />
    /// <seealso cref="Rotation" />
    public Fmod.Vector Scale
    {
        get => GetScale();
        set => SetScale(value);
    }

    private void SetPosition(in Fmod.Vector position)
    {
        ThrowIfDisposed();
        unsafe
        {
            fixed (Fmod.Vector* pPos = &position)
            {
                var result = _handle.SetPosition(pPos);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    private Fmod.Vector GetPosition()
    {
        ThrowIfDisposed();
        Fmod.Vector pos;
        unsafe
        {
            var result = _handle.GetPosition(&pos);
            FmodException.ThrowIfFailed(result);
        }

        return pos;
    }

    private void SetRotation(in Fmod.Vector forward, in Fmod.Vector up)
    {
        ThrowIfDisposed();
        unsafe
        {
            fixed (Fmod.Vector* pForward = &forward)
            fixed (Fmod.Vector* pUp = &up)
            {
                var result = _handle.SetRotation(pForward, pUp);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    private (Fmod.Vector Forward, Fmod.Vector Up) GetRotation()
    {
        ThrowIfDisposed();
        Fmod.Vector fwd;
        Fmod.Vector u;
        unsafe
        {
            var result = _handle.GetRotation(&fwd, &u);
            FmodException.ThrowIfFailed(result);
        }

        return (fwd, u);
    }

    private void SetScale(in Fmod.Vector scale)
    {
        ThrowIfDisposed();
        unsafe
        {
            fixed (Fmod.Vector* pScale = &scale)
            {
                var result = _handle.SetScale(pScale);
                FmodException.ThrowIfFailed(result);
            }
        }
    }

    private Fmod.Vector GetScale()
    {
        ThrowIfDisposed();
        Fmod.Vector sc;
        unsafe
        {
            var result = _handle.GetScale(&sc);
            FmodException.ThrowIfFailed(result);
        }

        return sc;
    }

    #endregion

    #region Object General

    /// <summary>
    ///     Whether an object is processed by the geometry engine.
    /// </summary>
    /// <remarks>
    ///     Allow object to be processed by the geometry engine.
    /// </remarks>
    public bool Active
    {
        get => GetActive();
        set => SetActive(value);
    }

    /// <summary>
    ///     Retrieves the maximum number of polygons and vertices allocatable for this object.
    /// </summary>
    /// <remarks>
    ///     The maximum number was set with <see cref="FmodSystem.CreateGeometry" />.
    /// </remarks>
    /// <seealso cref="NumPolygons" />
    /// <seealso cref="FmodSystem.CreateGeometry" />
    public (int MaxPolygons, int MaxVertices) MaxPolygons => GetMaxPolygons();

    /// <summary>
    ///     Retrieves the number of polygons in this object.
    /// </summary>
    /// <seealso cref="AddPolygon" />
    /// <seealso cref="MaxPolygons" />
    public int NumPolygons => GetNumPolygons();

    /// <summary>
    ///     A user value associated with this object.
    /// </summary>
    /// <remarks>
    ///     This property allows arbitrary user data to be attached to or retrieved from this object.
    /// </remarks>
    public IntPtr UserData
    {
        get => GetUserData();
        set => SetUserData(value);
    }

    private void SetActive(bool active)
    {
        ThrowIfDisposed();
        var result = _handle.SetActive(active);
        FmodException.ThrowIfFailed(result);
    }

    private bool GetActive()
    {
        ThrowIfDisposed();
        bool active;
        unsafe
        {
            var result = _handle.GetActive(&active);
            FmodException.ThrowIfFailed(result);
        }

        return active;
    }

    private (int MaxPolygons, int MaxVertices) GetMaxPolygons()
    {
        ThrowIfDisposed();
        int maxP, maxV;
        unsafe
        {
            var result = _handle.GetMaxPolygons(&maxP, &maxV);
            FmodException.ThrowIfFailed(result);
        }

        return (maxP, maxV);
    }

    private int GetNumPolygons()
    {
        ThrowIfDisposed();
        int numPolygons;
        unsafe
        {
            var result = _handle.GetNumPolygons(&numPolygons);
            FmodException.ThrowIfFailed(result);
        }

        return numPolygons;
    }

    private unsafe void SetUserData(IntPtr userData)
    {
        ThrowIfDisposed();
        var result = _handle.SetUserData((void*)userData);
        FmodException.ThrowIfFailed(result);
    }

    private unsafe IntPtr GetUserData()
    {
        ThrowIfDisposed();
        void* data;
        var result = _handle.GetUserData(&data);
        FmodException.ThrowIfFailed(result);
        return (IntPtr)data;
    }

    /// <summary>
    ///     Adds a polygon.
    /// </summary>
    /// <param name="directOcclusion">
    ///     Occlusion factor of the polygon for the direct path where 0 represents no occlusion and 1 represents full
    ///     occlusion.
    /// </param>
    /// <param name="reverbOcclusion">
    ///     Occlusion factor of the polygon for the reverb path where 0 represents no occlusion and 1 represents full
    ///     occlusion.
    /// </param>
    /// <param name="doubleSided">
    ///     True: Polygon is double-sided. False: Polygon is single sided, and the winding of the polygon (which determines
    ///     the polygon's normal) determines which side of the polygon will cause occlusion.
    /// </param>
    /// <param name="vertices">
    ///     Array of vertices located in object space. This must have at least 3 vertices.
    /// </param>
    /// <returns>
    ///     Polygon index. Use this with other per polygon based functions as a handle.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         All vertices must lay in the same plane otherwise behavior may be unpredictable. The polygon is assumed to be
    ///         convex. A non-convex polygon will produce unpredictable behavior. Polygons with zero area will be ignored.
    ///     </para>
    ///     <para>
    ///         Polygons cannot be added if already at the maximum number of polygons or if the addition of their vertices
    ///         would
    ///         result in exceeding the maximum number of vertices.
    ///     </para>
    ///     <para>
    ///         Vertices of an object are in object space, not world space, and so are relative to the position, or center of
    ///         the object. See <see cref="Position" />.
    ///     </para>
    /// </remarks>
    /// <seealso cref="SetPolygonAttributes" />
    /// <seealso cref="NumPolygons" />
    /// <seealso cref="MaxPolygons" />
    public int AddPolygon(
        float directOcclusion,
        float reverbOcclusion,
        bool doubleSided,
        ReadOnlySpan<Fmod.Vector> vertices)
    {
        ThrowIfDisposed();
        if (vertices.Length < 3)
            throw new ArgumentException("Polygon must have at least 3 vertices.", nameof(vertices));

        int polygonIndex;
        unsafe
        {
            fixed (Fmod.Vector* pVertices = vertices)
            {
                var result = _handle.AddPolygon(directOcclusion, reverbOcclusion, doubleSided, vertices.Length,
                    pVertices,
                    &polygonIndex);
                FmodException.ThrowIfFailed(result);
            }
        }

        return polygonIndex;
    }

    /// <summary>
    ///     Saves the geometry object as a serialized binary block to a user memory buffer.
    /// </summary>
    /// <returns>
    ///     A byte array containing the serialized geometry object.
    /// </returns>
    /// <remarks>
    ///     The data can be saved to a file if required and loaded later with <see cref="FmodSystem.LoadGeometry" />.
    /// </remarks>
    /// <seealso cref="FmodSystem.CreateGeometry" />
    /// <seealso cref="FmodSystem.LoadGeometry" />
    public byte[] Save()
    {
        ThrowIfDisposed();
        var size = 0;
        unsafe
        {
            var result = _handle.Save(null, &size);
            FmodException.ThrowIfFailed(result);

            if (size <= 0)
                return [];

            var buffer = new byte[size];
            fixed (byte* pBuffer = buffer)
            {
                result = _handle.Save(pBuffer, &size);
                FmodException.ThrowIfFailed(result);
            }

            return buffer;
        }
    }

    #endregion
}