using System.Collections.Generic;
using UnityEngine;

namespace VelocityX
{
    [CreateAssetMenu(menuName = "Velocity X/Vehicle Catalog", fileName = "VehicleCatalog")]
    public class VehicleCatalog : ScriptableObject
    {
        public List<VehicleData> vehicles = new List<VehicleData>();

        public VehicleData Get(string id)
        {
            foreach (var v in vehicles) if (v != null && v.id == id) return v;
            return vehicles.Count > 0 ? vehicles[0] : null;
        }

        public int IndexOf(string id)
        {
            for (int i = 0; i < vehicles.Count; i++) if (vehicles[i].id == id) return i;
            return 0;
        }
    }
}
