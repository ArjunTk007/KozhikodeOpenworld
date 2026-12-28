using UnityEngine;
using UnityEngine.Rendering;
namespace KozhikodeOpenWorld.World
{
    // Leave the time-of-day manager in charge of weather, colour and interiors.
    [ExecuteAlways] public sealed class KovoorAir : MonoBehaviour
    {
        private Camera active;
        private float density;
        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }
        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            Restore();
        }
        public static float Weight(Vector3 p)
        {
            var along = new Vector2(.9784f,.2069f);
            var delta = new Vector2(p.x-7263.3f,p.z-5210.8f);
            float t=Vector2.Dot(delta,along);
            float lateral=Mathf.Abs(delta.x*along.y-delta.y*along.x);
            return Mathf.SmoothStep(0,1,Mathf.Min(t,400-t)/38f)*Mathf.SmoothStep(0,1,(62-lateral)/30f);
        }
        private void Begin(ScriptableRenderContext context, Camera camera)
        {
            if(active || !RenderSettings.fog || camera.cameraType!=CameraType.Game || camera.transform.position.y<0) return;
            float weight=Weight(camera.transform.position);
            if(weight<=0) return;
            active=camera;
            density=RenderSettings.fogDensity;
            RenderSettings.fogDensity=Mathf.Lerp(density,Mathf.Max(.00325f,density),weight);
        }
        private void End(ScriptableRenderContext context, Camera camera)
        {
            if(active==camera) Restore();
        }
        private void Restore()
        {
            if(!ReferenceEquals(active,null)) RenderSettings.fogDensity=density;
            active=null;
        }
    }
}

