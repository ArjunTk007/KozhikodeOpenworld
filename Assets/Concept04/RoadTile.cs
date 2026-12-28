using UnityEngine;
using System.Collections.Generic;
namespace Kozhikode.Concept04
{
    public sealed class RoadTile : MonoBehaviour
    {
        public readonly List<Object> assets=new List<Object>();
        void OnDestroy(){foreach(var asset in assets) if(asset) Destroy(asset);}
    }
}
