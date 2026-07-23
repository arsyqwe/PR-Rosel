using UnityEngine;

[CreateAssetMenu(fileName = "VehicleSpecs", menuName = "Scriptable Objects/VehicleSpecs")]
public class VehicleSpecs : ScriptableObject
{
    [Header("Weight & Balance")]
    public float mass = 1840f;
    public Vector3 centerOfMass = new Vector3(0f, -0.30f, 0.12f);
    public Vector3 inertiaTensor = new Vector3(2850f, 3100f, 900f);

    [Header("Aerodynamics - Base Coefficients")]
    public float frontalArea = 2.23f;
    public float dragCoefficient = 0.34f;  
    public float downforceCoefficient = 0.18f;
    [Range(0f, 1f)] public float aeroBalance = 0.4f;

    [Header("Aerodynamics - Advanced (Ride Height & Yaw Effects)")]
    public float airDensityReference = 1.225f;
    public Vector3 centerOfPressurePosition = new Vector3(0f, 0.45f, -0.1f);
    public float yawSensitivity = 0.15f;
    public AnimationCurve dragVsRideHeight;
    public AnimationCurve downforceVsRideHeight;

    [Header("Chassis Geometry")]
    public float wheelBase = 2.84f;
    public float trackWidthFront = 1.636f;
    public float trackWidthRear = 1.592f;
    public float rollCenterHeightFront = 0.08f; 
    public float rollCenterHeightRear = 0.12f;
    [Range(0f, 1f)] public float antiDiveFront = 0.25f; 
    [Range(0f, 1f)]public float antiSquatRear = 0.30f;

    [Header("Fuel & Mass Distribution")]
    public float fuelTankCapacity = 60f;
    public Vector3 fuelTankPosition = new Vector3(0f, -0.15f, -1.2f);
    
    [Header("Brake System (Physical Twin)")]
    public float frontDiscEffectiveRadius = 0.165f; //390mm front disc
    public float rearDiscEffectiveRadius = 0.150f; // 360mm rear disc
    public float brakePadMu = 0.42f;      
    public float frontCaliperForce = 27488f; // 6 piston brake torque
    public float rearCaliperForce = 19792f;  //single brake torque
    public float maxFrontBrakeTorque;
    public float maxRearBrakeTorque;

    [Header("Mechanical Limits")]   
    public float maxSteerAngle = 38f;
    [Range(0f, 1f)] public float brakeBias = 0.65f;        [Tooltip("%65 to front")]
    [Range(0f, 1f)] public float ackermannPercent = 1f; 

    private void OnEnable()
    {
        RecalculateBrakeTorque();
    }

    private void OnValidate()
    {
        RecalculateBrakeTorque();
    }

    private void RecalculateBrakeTorque()
    {
        // Formül: 2 (iki pad) * Sürtünme * Tek Tarafın Piston Kuvveti * Efektif Yarıçap
        maxFrontBrakeTorque = 2f * brakePadMu * frontCaliperForce * frontDiscEffectiveRadius;
        maxRearBrakeTorque = 2f * brakePadMu * rearCaliperForce * rearDiscEffectiveRadius;
    }
}