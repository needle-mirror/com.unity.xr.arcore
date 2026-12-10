using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.XR.CoreUtils;
using UnityEngine.Scripting;
using UnityEngine.XR.ARSubsystems;

namespace UnityEngine.XR.ARCore
{
    /// <summary>
    /// The ARCore implementation of the [XRPlaneSubsystem](xref:UnityEngine.XR.ARSubsystems.XRPlaneSubsystem).
    /// Do not create this directly. Use the [SubsystemManager](xref:UnityEngine.SubsystemManager) instead.
    /// </summary>
    [Preserve]
    public sealed class ARCorePlaneSubsystem : XRPlaneSubsystem
    {
        class ARCoreProvider : Provider
        {
            public override void Start() => UnityARCore_planeTracking_startTracking();

            public override void Stop() => UnityARCore_planeTracking_stopTracking();

            public override XRPlaneGeometry GetPlaneGeometry(TrackableId trackableId)
            {
                var boundary = default(NativeArray<Vector2>);
                CopyBoundary(trackableId, Allocator.Temp, ref boundary);
                return boundary.IsCreated ? new XRPlaneGeometry(boundary, default, default) : default;
            }

            [Obsolete]
            public override void GetBoundary(
                TrackableId trackableId, Allocator allocator, ref NativeArray<Vector2> boundary)
                => CopyBoundary(trackableId, allocator, ref boundary);

            static unsafe void CopyBoundary(
                TrackableId trackableId, Allocator allocator, ref NativeArray<Vector2> boundary)
            {
                var plane = UnityARCore_planeTracking_acquireBoundary(trackableId, out var numPoints);

                NativeArrayUtils.EnsureExactSize(ref boundary, numPoints, allocator);

                if (!UnityARCore_planeTracking_tryCopyBoundary(plane, boundary.GetUnsafePtr()))
                {
                    boundary.Dispose();
                    return;
                }

                // ARCore is right-handed. Negating y converts to left-handed but also reverses the winding order,
                // so reverse the vertex order to restore it.
                for (var i = 0; i < boundary.Length; i++)
                {
                    boundary[i] = new Vector2(boundary[i].x, -boundary[i].y);
                }

                boundary.AsSpan().Reverse();
            }

            public override unsafe TrackableChanges<XRPlane> GetChanges(
                XRPlane defaultPlane,
                Allocator allocator)
            {
                int addedLength, updatedLength, removedLength, elementSize;
                void* addedPtr, updatedPtr, removedPtr;
                var context = UnityARCore_planeTracking_acquireChanges(
                    out addedPtr, out addedLength,
                    out updatedPtr, out updatedLength,
                    out removedPtr, out removedLength,
                    out elementSize);

                try
                {
                    return new TrackableChanges<XRPlane>(
                        addedPtr, addedLength,
                        updatedPtr, updatedLength,
                        removedPtr, removedLength,
                        defaultPlane, elementSize,
                        allocator);
                }
                finally
                {
                    UnityARCore_planeTracking_releaseChanges(context);
                }
            }

            public override void Destroy() => UnityARCore_planeTracking_destroy();

            public override PlaneDetectionMode requestedPlaneDetectionMode
            {
                get => GetRequestedPlaneDetectionMode();
                set => SetRequestedPlaneDetectionMode(value);
            }

            public override PlaneDetectionMode currentPlaneDetectionMode => GetCurrentPlaneDetectionMode();

            [DllImport(Constants.k_LibraryName)]
            static extern void UnityARCore_planeTracking_startTracking();

            [DllImport(Constants.k_LibraryName)]
            static extern void UnityARCore_planeTracking_stopTracking();

            [DllImport(Constants.k_LibraryName)]
            static unsafe extern void* UnityARCore_planeTracking_acquireChanges(
                out void* addedPtr, out int addedLength,
                out void* updatedPtr, out int updatedLength,
                out void* removedPtr, out int removedLength,
                out int elementSize);

            [DllImport(Constants.k_LibraryName)]
            static unsafe extern void UnityARCore_planeTracking_releaseChanges(void* changes);

            [DllImport(Constants.k_LibraryName, EntryPoint="UnityARCore_planeTracking_getRequestedPlaneDetectionMode")]
            static extern PlaneDetectionMode GetRequestedPlaneDetectionMode();

            [DllImport(Constants.k_LibraryName, EntryPoint="UnityARCore_planeTracking_setRequestedPlaneDetectionMode")]
            static extern void SetRequestedPlaneDetectionMode(PlaneDetectionMode mode);

            [DllImport(Constants.k_LibraryName, EntryPoint="UnityARCore_planeTracking_getCurrentPlaneDetectionMode")]
            static extern PlaneDetectionMode GetCurrentPlaneDetectionMode();

            [DllImport(Constants.k_LibraryName)]
            static extern void UnityARCore_planeTracking_destroy();

            [DllImport(Constants.k_LibraryName)]
            static unsafe extern void* UnityARCore_planeTracking_acquireBoundary(
                TrackableId trackableId, out int numPoints);

            [DllImport(Constants.k_LibraryName)]
            [return: MarshalAs(UnmanagedType.U1)]
            static unsafe extern bool UnityARCore_planeTracking_tryCopyBoundary(void* plane, void* boundaryOut);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void RegisterDescriptor()
        {
            if (!Api.platformAndroid || !Api.loaderPresent)
                return;

            var cinfo = new XRPlaneSubsystemDescriptor.Cinfo
            {
                id = "ARCore-Plane",
                providerType = typeof(ARCorePlaneSubsystem.ARCoreProvider),
                subsystemTypeOverride = typeof(ARCorePlaneSubsystem),
                supportsHorizontalPlaneDetection = true,
                supportsVerticalPlaneDetection = true,
                supportsArbitraryPlaneDetection = false,
                supportsBoundaryVerticesDelegate = () => true,
                supportsClassificationDelegate = () => false,
                supportsPlaneSubsumptionDelegate = () => true,
                supportedGeometryDelegate = () => PlaneGeometryType.BoundaryVertices,
            };

            XRPlaneSubsystemDescriptor.Register(cinfo);
        }
    }
}
