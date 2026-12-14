using Towerfall.Player.Visual;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// TEST ONLY (Assets/_Scratch, great sword stage 3C): special attack = ground slam (GS_Special_Slam.anim, derived from
/// "X Bot@Great Sword Casting.fbx": same motion, the two static holds shortened, ends in the pose closest to Idle).
/// Works on top of the approved holds and of the normal attack without modifying them (same layering as stage 3B):
///  - order 291: the animated arm pose is saved before GreatSwordGripTest (300) applies its Idle / Run hold;
///  - order 315: after GreatSwordAttackTest (310), the arms are blended back to the animated slam with the special weight and
///    the slam hold is applied: sword in the right fist following the Mixamo grip of each source frame, blade and guard kept
///    off the helmet, the arms, the torso and the ground, left fist on the hilt (ArmIK, turn around the hilt, elbow search);
///  - order 340: after GreatSwordFirstPerson (320) and the normal attack's first person (330), the first-person sword follows
///    its own camera-space path (designed for the view, timed by the copy's clip frame: same impact frame), both copy
///    hands are put back on the hilt, the copy torso keeps its Idle pose (no chest / pauldron in the view).
/// The impact is only marked (frame, flag, temporary ground marker). No damage, hitboxes, shock waves or combat logic.
/// Test controls: right mouse or E = special attack (only from Idle / Run).
/// </summary>
[DefaultExecutionOrder(315)]
public class GreatSwordSpecialTest : MonoBehaviour
{
    [Header("References")]
    public GreatSwordGripTest grip;
    public GreatSwordFirstPerson firstPerson;

    [Header("Animator (AC_GreatSword_Test)")]
    public string specialTrigger = "Special", specialState = "Special", attackTrigger = "Attack";

    [Header("Derived clip -> source clip (Casting, 30 fps): source frame of each derived frame")]
    public float[] sourceFramePerFrame = { 0f, 1.25f, 2.5f, 3.75f, 5f, 6.25f, 7.5f, 8.731f, 9.886f, 10.989f, 12.089f, 13.189f, 14.289f, 15.389f, 16.489f, 17.589f, 18.689f, 19.795f, 21.777f, 25.737f, 29.737f, 33.737f, 37.737f, 40.771f, 41.962f, 43.062f, 44.162f, 45.262f, 46.362f, 47.462f, 48.562f, 49.662f, 50.762f, 51.862f, 52.962f, 54.062f, 55.162f, 56.262f, 57.357f, 58.413f, 59.426f, 60.426f, 61.425f, 62.425f, 63.425f, 64.425f, 65.426f, 66.426f, 67.426f, 68.426f, 69.426f, 70.426f, 71.426f, 72.426f, 73.551f, 75.624f, 78.224f, 80.824f, 83.424f, 86.024f, 88.623f, 91.223f, 93.823f, 96.423f, 99.023f, 101.623f, 103.671f, 104.888f, 106.038f, 107.188f, 108.338f, 109.488f, 110.638f, 111.788f, 112.938f, 114.088f, 115.238f, 116.388f, 117.538f, 118.688f, 119.838f, 120.988f, 122.138f, 123.288f, 124.448f, 125.674f, 126.967f, 128.267f, 129.568f, 130.868f, 132.168f, 133.468f, 134.768f, 136.068f, 137.368f, 138.668f, 139.968f, 140f };
    [Tooltip("Source frame (Casting) at which the blade reaches the ground.")]
    public float impactSourceFrame = 72f;
    [Tooltip("How long the temporary ground marker stays visible after the impact (seconds).")]
    public float impactMarkerTime = 0.35f;
    public bool showImpactMarker = true;

    [Header("Mixamo grip per SOURCE frame (measured on the X Bot: hilt axis in the right-hand basis, left-hand basis relative to the right)")]
    public Vector3[] hiltAxisPerFrame = { new Vector3(0.547f, 0.836f, -0.053f), new Vector3(0.552f, 0.833f, -0.042f), new Vector3(0.556f, 0.831f, -0.019f), new Vector3(0.536f, 0.844f, -0.021f), new Vector3(0.515f, 0.856f, -0.039f), new Vector3(0.505f, 0.862f, -0.033f), new Vector3(0.516f, 0.857f, 0.003f), new Vector3(0.539f, 0.841f, 0.034f), new Vector3(0.576f, 0.816f, 0.045f), new Vector3(0.632f, 0.772f, 0.067f), new Vector3(0.660f, 0.750f, 0.048f), new Vector3(0.646f, 0.762f, 0.048f), new Vector3(0.645f, 0.763f, 0.039f), new Vector3(0.621f, 0.779f, 0.090f), new Vector3(0.606f, 0.783f, 0.141f), new Vector3(0.574f, 0.802f, 0.163f), new Vector3(0.531f, 0.824f, 0.196f), new Vector3(0.482f, 0.849f, 0.217f), new Vector3(0.433f, 0.874f, 0.222f), new Vector3(0.420f, 0.879f, 0.225f), new Vector3(0.423f, 0.879f, 0.219f), new Vector3(0.426f, 0.880f, 0.212f), new Vector3(0.431f, 0.877f, 0.215f), new Vector3(0.432f, 0.875f, 0.218f), new Vector3(0.430f, 0.879f, 0.205f), new Vector3(0.429f, 0.882f, 0.195f), new Vector3(0.432f, 0.880f, 0.197f), new Vector3(0.437f, 0.874f, 0.212f), new Vector3(0.445f, 0.867f, 0.225f), new Vector3(0.449f, 0.863f, 0.230f), new Vector3(0.451f, 0.862f, 0.232f), new Vector3(0.453f, 0.861f, 0.232f), new Vector3(0.454f, 0.862f, 0.226f), new Vector3(0.455f, 0.863f, 0.221f), new Vector3(0.457f, 0.862f, 0.217f), new Vector3(0.458f, 0.864f, 0.209f), new Vector3(0.457f, 0.866f, 0.203f), new Vector3(0.461f, 0.864f, 0.202f), new Vector3(0.471f, 0.858f, 0.205f), new Vector3(0.479f, 0.852f, 0.209f), new Vector3(0.486f, 0.848f, 0.211f), new Vector3(0.488f, 0.845f, 0.217f), new Vector3(0.481f, 0.849f, 0.218f), new Vector3(0.470f, 0.855f, 0.219f), new Vector3(0.470f, 0.859f, 0.203f), new Vector3(0.488f, 0.858f, 0.162f), new Vector3(0.524f, 0.843f, 0.124f), new Vector3(0.552f, 0.825f, 0.124f), new Vector3(0.522f, 0.845f, 0.115f), new Vector3(0.464f, 0.875f, 0.134f), new Vector3(0.442f, 0.872f, 0.210f), new Vector3(0.406f, 0.886f, 0.225f), new Vector3(0.379f, 0.892f, 0.245f), new Vector3(0.399f, 0.874f, 0.278f), new Vector3(0.395f, 0.869f, 0.297f), new Vector3(0.421f, 0.855f, 0.304f), new Vector3(0.430f, 0.846f, 0.315f), new Vector3(0.427f, 0.846f, 0.320f), new Vector3(0.450f, 0.841f, 0.300f), new Vector3(0.467f, 0.833f, 0.298f), new Vector3(0.464f, 0.831f, 0.306f), new Vector3(0.459f, 0.844f, 0.279f), new Vector3(0.421f, 0.869f, 0.259f), new Vector3(0.365f, 0.892f, 0.268f), new Vector3(0.371f, 0.908f, 0.197f), new Vector3(0.391f, 0.902f, 0.184f), new Vector3(0.470f, 0.872f, 0.135f), new Vector3(0.555f, 0.828f, 0.084f), new Vector3(0.621f, 0.780f, 0.078f), new Vector3(0.631f, 0.773f, 0.061f), new Vector3(0.586f, 0.807f, 0.077f), new Vector3(0.608f, 0.792f, 0.050f), new Vector3(0.460f, 0.880f, 0.118f), new Vector3(0.354f, 0.922f, 0.158f), new Vector3(0.364f, 0.923f, 0.123f), new Vector3(0.388f, 0.913f, 0.128f), new Vector3(0.404f, 0.905f, 0.135f), new Vector3(0.401f, 0.907f, 0.129f), new Vector3(0.396f, 0.907f, 0.139f), new Vector3(0.401f, 0.904f, 0.147f), new Vector3(0.409f, 0.900f, 0.148f), new Vector3(0.416f, 0.897f, 0.150f), new Vector3(0.422f, 0.896f, 0.138f), new Vector3(0.429f, 0.895f, 0.120f), new Vector3(0.439f, 0.890f, 0.127f), new Vector3(0.443f, 0.887f, 0.129f), new Vector3(0.444f, 0.888f, 0.122f), new Vector3(0.447f, 0.885f, 0.129f), new Vector3(0.450f, 0.882f, 0.138f), new Vector3(0.450f, 0.882f, 0.144f), new Vector3(0.448f, 0.881f, 0.149f), new Vector3(0.450f, 0.880f, 0.154f), new Vector3(0.452f, 0.878f, 0.157f), new Vector3(0.455f, 0.876f, 0.157f), new Vector3(0.457f, 0.876f, 0.155f), new Vector3(0.459f, 0.876f, 0.149f), new Vector3(0.461f, 0.875f, 0.144f), new Vector3(0.462f, 0.875f, 0.145f), new Vector3(0.464f, 0.874f, 0.145f), new Vector3(0.467f, 0.873f, 0.143f), new Vector3(0.466f, 0.873f, 0.142f), new Vector3(0.462f, 0.875f, 0.144f), new Vector3(0.456f, 0.878f, 0.149f), new Vector3(0.452f, 0.872f, 0.190f), new Vector3(0.446f, 0.866f, 0.227f), new Vector3(0.446f, 0.865f, 0.232f), new Vector3(0.445f, 0.867f, 0.224f), new Vector3(0.394f, 0.890f, 0.228f), new Vector3(0.404f, 0.891f, 0.206f), new Vector3(0.429f, 0.887f, 0.170f), new Vector3(0.446f, 0.886f, 0.126f), new Vector3(0.488f, 0.864f, 0.126f), new Vector3(0.458f, 0.880f, 0.125f), new Vector3(0.413f, 0.897f, 0.156f), new Vector3(0.366f, 0.911f, 0.191f), new Vector3(0.335f, 0.920f, 0.204f), new Vector3(0.338f, 0.918f, 0.209f), new Vector3(0.377f, 0.905f, 0.199f), new Vector3(0.394f, 0.906f, 0.153f), new Vector3(0.418f, 0.896f, 0.147f), new Vector3(0.447f, 0.881f, 0.157f), new Vector3(0.465f, 0.872f, 0.152f), new Vector3(0.481f, 0.864f, 0.149f), new Vector3(0.479f, 0.868f, 0.132f), new Vector3(0.473f, 0.877f, 0.091f), new Vector3(0.471f, 0.879f, 0.072f), new Vector3(0.469f, 0.880f, 0.077f), new Vector3(0.475f, 0.876f, 0.087f), new Vector3(0.478f, 0.875f, 0.078f), new Vector3(0.483f, 0.873f, 0.067f), new Vector3(0.489f, 0.871f, 0.057f), new Vector3(0.491f, 0.870f, 0.048f), new Vector3(0.491f, 0.870f, 0.045f), new Vector3(0.487f, 0.872f, 0.045f), new Vector3(0.483f, 0.875f, 0.040f), new Vector3(0.482f, 0.876f, 0.034f), new Vector3(0.486f, 0.874f, 0.026f), new Vector3(0.498f, 0.867f, 0.017f), new Vector3(0.515f, 0.857f, 0.014f), new Vector3(0.530f, 0.848f, 0.006f), new Vector3(0.538f, 0.843f, -0.008f), new Vector3(0.539f, 0.842f, -0.022f), new Vector3(0.538f, 0.842f, -0.030f), new Vector3(0.542f, 0.839f, -0.041f), new Vector3(0.547f, 0.836f, -0.053f) };
    public Quaternion[] leftHandPerFrame = { new Quaternion(0.062f, 0.580f, -0.214f, 0.783f), new Quaternion(0.052f, 0.555f, -0.210f, 0.803f), new Quaternion(0.042f, 0.531f, -0.200f, 0.822f), new Quaternion(0.026f, 0.499f, -0.191f, 0.845f), new Quaternion(0.018f, 0.468f, -0.185f, 0.864f), new Quaternion(0.015f, 0.454f, -0.181f, 0.872f), new Quaternion(0.020f, 0.458f, -0.176f, 0.871f), new Quaternion(0.028f, 0.473f, -0.164f, 0.865f), new Quaternion(0.030f, 0.497f, -0.149f, 0.854f), new Quaternion(0.045f, 0.520f, -0.130f, 0.843f), new Quaternion(0.052f, 0.543f, -0.113f, 0.831f), new Quaternion(0.050f, 0.559f, -0.087f, 0.823f), new Quaternion(0.050f, 0.568f, -0.075f, 0.818f), new Quaternion(0.056f, 0.562f, -0.063f, 0.823f), new Quaternion(0.051f, 0.546f, -0.056f, 0.834f), new Quaternion(0.048f, 0.505f, -0.059f, 0.860f), new Quaternion(0.050f, 0.459f, -0.067f, 0.884f), new Quaternion(0.048f, 0.416f, -0.077f, 0.905f), new Quaternion(0.052f, 0.371f, -0.088f, 0.923f), new Quaternion(0.058f, 0.341f, -0.096f, 0.933f), new Quaternion(0.054f, 0.333f, -0.098f, 0.936f), new Quaternion(0.047f, 0.329f, -0.095f, 0.938f), new Quaternion(0.051f, 0.329f, -0.097f, 0.938f), new Quaternion(0.050f, 0.329f, -0.104f, 0.937f), new Quaternion(0.047f, 0.328f, -0.110f, 0.937f), new Quaternion(0.048f, 0.330f, -0.115f, 0.936f), new Quaternion(0.048f, 0.333f, -0.117f, 0.934f), new Quaternion(0.044f, 0.339f, -0.116f, 0.932f), new Quaternion(0.041f, 0.345f, -0.117f, 0.930f), new Quaternion(0.039f, 0.349f, -0.121f, 0.928f), new Quaternion(0.034f, 0.352f, -0.125f, 0.927f), new Quaternion(0.031f, 0.354f, -0.130f, 0.926f), new Quaternion(0.028f, 0.355f, -0.134f, 0.925f), new Quaternion(0.026f, 0.356f, -0.137f, 0.924f), new Quaternion(0.025f, 0.357f, -0.142f, 0.923f), new Quaternion(0.022f, 0.359f, -0.149f, 0.921f), new Quaternion(0.017f, 0.360f, -0.155f, 0.920f), new Quaternion(0.015f, 0.363f, -0.157f, 0.918f), new Quaternion(0.015f, 0.365f, -0.159f, 0.917f), new Quaternion(0.015f, 0.368f, -0.160f, 0.916f), new Quaternion(0.011f, 0.371f, -0.163f, 0.914f), new Quaternion(0.007f, 0.375f, -0.163f, 0.912f), new Quaternion(0.004f, 0.374f, -0.166f, 0.912f), new Quaternion(0.014f, 0.359f, -0.178f, 0.916f), new Quaternion(0.034f, 0.325f, -0.205f, 0.923f), new Quaternion(0.049f, 0.272f, -0.239f, 0.931f), new Quaternion(0.053f, 0.226f, -0.264f, 0.936f), new Quaternion(0.044f, 0.214f, -0.268f, 0.938f), new Quaternion(0.030f, 0.217f, -0.260f, 0.941f), new Quaternion(0.013f, 0.237f, -0.245f, 0.940f), new Quaternion(0.009f, 0.269f, -0.227f, 0.936f), new Quaternion(0.003f, 0.292f, -0.210f, 0.933f), new Quaternion(-0.002f, 0.316f, -0.183f, 0.931f), new Quaternion(0.003f, 0.352f, -0.163f, 0.922f), new Quaternion(0.016f, 0.378f, -0.146f, 0.914f), new Quaternion(0.026f, 0.413f, -0.133f, 0.901f), new Quaternion(0.038f, 0.440f, -0.118f, 0.890f), new Quaternion(0.046f, 0.459f, -0.104f, 0.881f), new Quaternion(0.055f, 0.475f, -0.106f, 0.872f), new Quaternion(0.068f, 0.493f, -0.104f, 0.861f), new Quaternion(0.086f, 0.503f, -0.100f, 0.854f), new Quaternion(0.093f, 0.512f, -0.104f, 0.847f), new Quaternion(0.100f, 0.523f, -0.101f, 0.840f), new Quaternion(0.115f, 0.533f, -0.096f, 0.833f), new Quaternion(0.120f, 0.542f, -0.104f, 0.825f), new Quaternion(0.118f, 0.558f, -0.116f, 0.813f), new Quaternion(0.098f, 0.567f, -0.139f, 0.806f), new Quaternion(0.086f, 0.571f, -0.160f, 0.801f), new Quaternion(0.090f, 0.563f, -0.169f, 0.804f), new Quaternion(0.102f, 0.536f, -0.170f, 0.821f), new Quaternion(0.123f, 0.494f, -0.166f, 0.845f), new Quaternion(0.146f, 0.452f, -0.159f, 0.865f), new Quaternion(0.161f, 0.419f, -0.154f, 0.880f), new Quaternion(0.166f, 0.413f, -0.150f, 0.883f), new Quaternion(0.166f, 0.410f, -0.155f, 0.883f), new Quaternion(0.170f, 0.411f, -0.150f, 0.883f), new Quaternion(0.164f, 0.413f, -0.143f, 0.884f), new Quaternion(0.167f, 0.411f, -0.147f, 0.884f), new Quaternion(0.167f, 0.412f, -0.153f, 0.882f), new Quaternion(0.167f, 0.412f, -0.151f, 0.883f), new Quaternion(0.168f, 0.410f, -0.149f, 0.884f), new Quaternion(0.168f, 0.410f, -0.149f, 0.884f), new Quaternion(0.170f, 0.409f, -0.149f, 0.884f), new Quaternion(0.171f, 0.408f, -0.151f, 0.884f), new Quaternion(0.171f, 0.410f, -0.152f, 0.883f), new Quaternion(0.170f, 0.411f, -0.153f, 0.882f), new Quaternion(0.170f, 0.411f, -0.154f, 0.882f), new Quaternion(0.170f, 0.412f, -0.153f, 0.882f), new Quaternion(0.169f, 0.413f, -0.152f, 0.882f), new Quaternion(0.169f, 0.413f, -0.152f, 0.882f), new Quaternion(0.170f, 0.414f, -0.152f, 0.881f), new Quaternion(0.170f, 0.414f, -0.151f, 0.881f), new Quaternion(0.170f, 0.414f, -0.151f, 0.882f), new Quaternion(0.170f, 0.413f, -0.150f, 0.882f), new Quaternion(0.169f, 0.413f, -0.149f, 0.882f), new Quaternion(0.169f, 0.412f, -0.149f, 0.883f), new Quaternion(0.168f, 0.411f, -0.148f, 0.884f), new Quaternion(0.167f, 0.411f, -0.148f, 0.884f), new Quaternion(0.168f, 0.410f, -0.148f, 0.884f), new Quaternion(0.170f, 0.409f, -0.148f, 0.884f), new Quaternion(0.171f, 0.407f, -0.151f, 0.884f), new Quaternion(0.168f, 0.409f, -0.154f, 0.884f), new Quaternion(0.163f, 0.413f, -0.161f, 0.881f), new Quaternion(0.156f, 0.427f, -0.171f, 0.874f), new Quaternion(0.150f, 0.441f, -0.179f, 0.867f), new Quaternion(0.145f, 0.450f, -0.200f, 0.858f), new Quaternion(0.137f, 0.459f, -0.211f, 0.852f), new Quaternion(0.126f, 0.467f, -0.226f, 0.845f), new Quaternion(0.117f, 0.482f, -0.238f, 0.835f), new Quaternion(0.110f, 0.493f, -0.246f, 0.827f), new Quaternion(0.102f, 0.503f, -0.250f, 0.821f), new Quaternion(0.097f, 0.517f, -0.249f, 0.813f), new Quaternion(0.097f, 0.518f, -0.253f, 0.812f), new Quaternion(0.095f, 0.527f, -0.246f, 0.808f), new Quaternion(0.092f, 0.537f, -0.239f, 0.803f), new Quaternion(0.096f, 0.545f, -0.231f, 0.800f), new Quaternion(0.100f, 0.552f, -0.220f, 0.798f), new Quaternion(0.102f, 0.562f, -0.207f, 0.794f), new Quaternion(0.103f, 0.563f, -0.200f, 0.795f), new Quaternion(0.105f, 0.567f, -0.189f, 0.795f), new Quaternion(0.107f, 0.572f, -0.180f, 0.793f), new Quaternion(0.107f, 0.579f, -0.170f, 0.790f), new Quaternion(0.111f, 0.584f, -0.165f, 0.787f), new Quaternion(0.110f, 0.582f, -0.163f, 0.789f), new Quaternion(0.108f, 0.578f, -0.166f, 0.791f), new Quaternion(0.107f, 0.576f, -0.170f, 0.793f), new Quaternion(0.107f, 0.575f, -0.172f, 0.793f), new Quaternion(0.107f, 0.577f, -0.173f, 0.791f), new Quaternion(0.102f, 0.580f, -0.174f, 0.789f), new Quaternion(0.099f, 0.580f, -0.178f, 0.789f), new Quaternion(0.097f, 0.580f, -0.182f, 0.788f), new Quaternion(0.095f, 0.579f, -0.185f, 0.788f), new Quaternion(0.093f, 0.580f, -0.188f, 0.787f), new Quaternion(0.089f, 0.580f, -0.189f, 0.787f), new Quaternion(0.085f, 0.581f, -0.190f, 0.787f), new Quaternion(0.081f, 0.582f, -0.190f, 0.786f), new Quaternion(0.077f, 0.583f, -0.192f, 0.786f), new Quaternion(0.074f, 0.582f, -0.195f, 0.786f), new Quaternion(0.073f, 0.582f, -0.201f, 0.785f), new Quaternion(0.070f, 0.582f, -0.206f, 0.784f), new Quaternion(0.067f, 0.582f, -0.211f, 0.783f), new Quaternion(0.063f, 0.582f, -0.213f, 0.782f), new Quaternion(0.062f, 0.582f, -0.212f, 0.783f), new Quaternion(0.062f, 0.581f, -0.214f, 0.783f), new Quaternion(0.062f, 0.580f, -0.214f, 0.783f) };

    [Header("Third-person slam hold")]
    public float leftAutoRollMax = 45f;
    [Range(0f, 1f)] public float leftElbowSearch = 1f;
    public float elbowSearchStay = 1.0f, elbowSearchTorso = 0.30f;
    [Range(0f, 1f)] public float leftWrap = 1f;
    [Tooltip("Blade and guard kept off the helmet (helmetPoints), the arms and the torso by turning the sword around the right fist (only as much as needed, up to avoidMax).")]
    public float armRadius = 0.06f, torsoRadius = 0.15f, avoidClearance = 0.02f, avoidMax = 45f;
    public float avoidSpeed = 720f;
    [Tooltip("Avoidance turn per SOURCE frame in the right forearm's space, calibrated offline (empty = only the live, rate-limited avoidance).")]
    public Quaternion[] avoidPerFrame = new Quaternion[0];
    [Tooltip("Helmet shape: points in the head bone's space (voxel centroids of the real helmet mesh, measured in Idle), each with this radius.")]
    public Vector3[] helmetPoints = { new Vector3(0.272f, -0.007f, 0.496f), new Vector3(0.169f, -0.228f, 0.376f), new Vector3(0.177f, -0.199f, 0.391f), new Vector3(0.169f, -0.257f, 0.393f), new Vector3(0.148f, -0.159f, 0.373f), new Vector3(0.155f, -0.178f, 0.346f), new Vector3(0.159f, -0.207f, 0.437f), new Vector3(0.165f, -0.17f, 0.33f), new Vector3(0.163f, -0.245f, 0.46f), new Vector3(0.188f, -0.142f, 0.333f), new Vector3(0.196f, -0.18f, 0.363f), new Vector3(0.173f, -0.086f, 0.323f), new Vector3(0.211f, -0.098f, 0.323f), new Vector3(0.223f, -0.043f, 0.314f), new Vector3(0.248f, -0.075f, 0.343f), new Vector3(0.234f, -0.107f, 0.371f), new Vector3(0.239f, -0.006f, 0.293f), new Vector3(0.193f, 0.003f, 0.3f), new Vector3(0.256f, 0.049f, 0.276f), new Vector3(0.268f, -0.035f, 0.368f), new Vector3(0.245f, -0.071f, 0.413f), new Vector3(0.216f, -0.155f, 0.386f), new Vector3(0.192f, -0.105f, 0.425f), new Vector3(0.198f, -0.158f, 0.423f), new Vector3(0.161f, -0.064f, 0.403f), new Vector3(0.144f, -0.104f, 0.37f), new Vector3(0.212f, -0.135f, 0.508f), new Vector3(0.193f, -0.109f, 0.486f), new Vector3(0.23f, -0.111f, 0.468f), new Vector3(0.21f, -0.068f, 0.463f), new Vector3(-0.133f, -0.06f, -0.007f), new Vector3(-0.112f, -0.079f, 0.028f), new Vector3(0.264f, -0.007f, 0.462f), new Vector3(0.248f, 0.014f, 0.433f), new Vector3(0.274f, 0.031f, 0.384f), new Vector3(0.212f, -0.011f, 0.434f), new Vector3(0.203f, 0.061f, 0.414f), new Vector3(0.189f, 0.015f, 0.429f), new Vector3(0.186f, -0.021f, 0.439f), new Vector3(0.167f, 0f, 0.409f), new Vector3(0.146f, 0.073f, 0.352f), new Vector3(0.143f, 0.022f, 0.382f), new Vector3(0.178f, 0.113f, 0.38f), new Vector3(0.153f, -0.003f, 0.348f), new Vector3(0.126f, 0.101f, 0.318f), new Vector3(0.144f, 0.044f, 0.32f), new Vector3(0.171f, 0.056f, 0.286f), new Vector3(0.154f, -0.046f, 0.351f), new Vector3(0.206f, 0.041f, 0.278f), new Vector3(0.187f, 0.08f, 0.255f), new Vector3(0.149f, 0.128f, 0.347f), new Vector3(0.194f, 0.147f, 0.387f), new Vector3(0.242f, 0.164f, 0.386f), new Vector3(0.24f, 0.094f, 0.426f), new Vector3(0.264f, 0.05f, 0.452f), new Vector3(0.28f, 0.01f, 0.472f), new Vector3(-0.106f, -0.046f, 0.18f), new Vector3(-0.079f, -0.012f, 0.205f), new Vector3(-0.081f, -0.065f, 0.183f), new Vector3(-0.137f, 0.007f, 0.159f), new Vector3(-0.064f, -0.043f, 0.205f), new Vector3(-0.035f, -0.032f, 0.204f), new Vector3(-0.105f, 0.025f, 0.187f), new Vector3(-0.049f, 0.038f, 0.236f), new Vector3(-0.148f, -0.027f, 0.134f), new Vector3(-0.125f, -0.065f, 0.141f), new Vector3(-0.116f, -0.066f, 0.115f), new Vector3(-0.14f, -0.008f, 0.086f), new Vector3(-0.131f, 0.018f, 0.125f), new Vector3(-0.143f, 0.063f, 0.104f), new Vector3(-0.135f, 0.082f, 0.157f), new Vector3(-0.087f, 0.088f, 0.212f), new Vector3(-0.105f, 0.12f, 0.197f), new Vector3(-0.093f, 0.146f, 0.174f), new Vector3(-0.127f, 0.112f, 0.136f), new Vector3(-0.104f, 0.184f, 0.15f), new Vector3(-0.093f, -0.083f, 0.159f), new Vector3(-0.136f, -0.082f, 0.078f), new Vector3(-0.046f, -0.069f, 0.168f), new Vector3(-0.069f, -0.117f, 0.118f), new Vector3(-0.166f, -0.059f, 0.033f), new Vector3(0.004f, -0.092f, 0.169f), new Vector3(-0.013f, -0.136f, 0.132f), new Vector3(0.031f, -0.123f, 0.145f), new Vector3(0.071f, -0.12f, 0.138f), new Vector3(0.011f, -0.139f, 0.1f), new Vector3(0.043f, -0.154f, 0.108f), new Vector3(0.099f, -0.131f, 0.105f), new Vector3(0.082f, -0.153f, 0.081f), new Vector3(0.138f, -0.122f, 0.057f), new Vector3(0.129f, -0.139f, 0.033f), new Vector3(0.087f, -0.109f, 0.016f), new Vector3(0.047f, -0.125f, 0.06f), new Vector3(-0.015f, 0.015f, 0.245f), new Vector3(0.02f, -0.005f, 0.243f), new Vector3(-0.064f, 0.101f, 0.209f), new Vector3(0.027f, -0.059f, 0.213f), new Vector3(0.062f, -0.028f, 0.235f), new Vector3(0.092f, -0.024f, 0.221f), new Vector3(-0.022f, 0.048f, 0.233f), new Vector3(0.042f, 0.037f, 0.241f), new Vector3(0.014f, 0.083f, 0.236f), new Vector3(0.087f, 0.055f, 0.231f), new Vector3(-0.016f, 0.124f, 0.216f), new Vector3(0.112f, 0.004f, 0.221f), new Vector3(-0.05f, 0.156f, 0.188f), new Vector3(-0.029f, 0.186f, 0.167f), new Vector3(0.157f, 0.008f, 0.191f), new Vector3(0.049f, 0.111f, 0.225f), new Vector3(0.133f, 0.094f, 0.252f), new Vector3(0.195f, 0.032f, 0.149f), new Vector3(0.188f, -0.017f, 0.14f), new Vector3(0.181f, 0.078f, 0.162f), new Vector3(0.151f, 0.061f, 0.199f), new Vector3(0.151f, 0.111f, 0.205f), new Vector3(0.12f, 0.144f, 0.207f), new Vector3(0.08f, 0.138f, 0.207f), new Vector3(0.09f, 0.193f, 0.171f), new Vector3(0.06f, 0.163f, 0.202f), new Vector3(0.022f, 0.169f, 0.191f), new Vector3(-0.011f, 0.239f, 0.123f), new Vector3(0.048f, 0.209f, 0.148f), new Vector3(0.024f, 0.224f, 0.127f), new Vector3(0.075f, 0.219f, 0.118f), new Vector3(0.122f, 0.197f, 0.141f), new Vector3(0.074f, 0.23f, 0.085f), new Vector3(-0.06f, 0.218f, 0.141f), new Vector3(0.023f, 0.272f, 0.116f), new Vector3(0.045f, 0.263f, 0.093f), new Vector3(-0.04f, 0.294f, 0.091f), new Vector3(0f, 0.3f, 0.054f), new Vector3(-0.165f, 0.014f, 0.064f), new Vector3(-0.18f, -0.015f, 0.033f), new Vector3(-0.169f, 0.011f, -0.012f), new Vector3(-0.167f, -0.051f, -0.015f), new Vector3(-0.171f, -0.029f, -0.055f), new Vector3(-0.143f, 0.033f, 0.013f), new Vector3(-0.159f, 0.041f, -0.027f), new Vector3(-0.143f, -0.028f, -0.09f), new Vector3(-0.147f, 0.062f, -0.076f), new Vector3(-0.159f, 0.018f, -0.122f), new Vector3(-0.158f, -0.005f, -0.14f), new Vector3(-0.114f, -0.014f, -0.126f), new Vector3(-0.101f, -0.034f, -0.101f), new Vector3(-0.118f, 0.053f, -0.042f), new Vector3(-0.079f, 0.069f, -0.085f), new Vector3(-0.117f, 0.075f, -0.027f), new Vector3(-0.08f, 0.085f, -0.079f), new Vector3(-0.058f, 0.137f, -0.04f), new Vector3(-0.124f, 0.042f, -0.049f), new Vector3(-0.094f, 0.123f, 0.003f), new Vector3(-0.107f, 0.181f, -0.065f), new Vector3(-0.137f, 0.174f, -0.021f), new Vector3(-0.119f, 0.081f, 0.064f), new Vector3(-0.142f, 0.123f, 0.042f), new Vector3(-0.151f, 0.113f, 0.088f), new Vector3(-0.141f, 0.127f, 0.122f), new Vector3(-0.133f, 0.161f, 0.083f), new Vector3(-0.146f, 0.157f, 0.018f), new Vector3(-0.111f, 0.21f, 0.001f), new Vector3(-0.124f, 0.186f, 0.052f), new Vector3(-0.129f, -0.043f, -0.057f), new Vector3(-0.117f, -0.052f, -0.045f), new Vector3(-0.09f, 0.192f, 0.109f), new Vector3(-0.066f, 0.254f, 0.118f), new Vector3(-0.09f, 0.225f, 0.102f), new Vector3(-0.077f, 0.26f, 0.04f), new Vector3(0.128f, -0.051f, 0.211f), new Vector3(0.146f, -0.031f, 0.184f), new Vector3(0.173f, -0.045f, 0.176f), new Vector3(0.074f, -0.094f, 0.173f), new Vector3(0.104f, -0.085f, 0.177f), new Vector3(0.135f, -0.092f, 0.137f), new Vector3(0.205f, -0.033f, 0.136f), new Vector3(0.168f, -0.082f, 0.092f), new Vector3(0.258f, 0.106f, 0.242f), new Vector3(0.279f, 0.089f, 0.318f), new Vector3(0.245f, 0.096f, 0.25f), new Vector3(0.266f, 0.018f, 0.311f), new Vector3(0.269f, -0.013f, 0.357f), new Vector3(0.277f, 0.127f, 0.296f), new Vector3(0.289f, 0.051f, 0.344f), new Vector3(0.276f, 0.07f, 0.361f), new Vector3(0.294f, 0.115f, 0.35f), new Vector3(0.274f, 0.166f, 0.338f), new Vector3(0.273f, 0.111f, 0.41f), new Vector3(0.288f, 0.052f, 0.418f), new Vector3(-0.077f, 0.149f, 0.122f), new Vector3(-0.09f, 0.131f, 0.097f), new Vector3(0.214f, 0.201f, 0.35f), new Vector3(0.164f, 0.173f, 0.339f), new Vector3(0.134f, 0.138f, 0.298f), new Vector3(0.124f, 0.174f, 0.264f), new Vector3(0.112f, 0.172f, 0.228f), new Vector3(0.147f, 0.213f, 0.307f), new Vector3(0.172f, 0.241f, 0.273f), new Vector3(0.243f, 0.208f, 0.313f), new Vector3(0.2f, 0.235f, 0.297f), new Vector3(0.251f, 0.214f, 0.279f), new Vector3(0.212f, 0.232f, 0.233f), new Vector3(0.249f, 0.194f, 0.248f), new Vector3(0.274f, 0.156f, 0.277f), new Vector3(0.15f, 0.245f, 0.232f), new Vector3(0.112f, 0.223f, 0.218f), new Vector3(0.158f, 0.231f, 0.187f), new Vector3(0.222f, 0.151f, 0.215f), new Vector3(0.169f, 0.118f, 0.169f), new Vector3(0.161f, 0.159f, 0.149f), new Vector3(-0.043f, 0.187f, 0.072f), new Vector3(-0.063f, 0.166f, 0.046f), new Vector3(-0.038f, 0.263f, 0.006f), new Vector3(-0.023f, -0.008f, -0.137f), new Vector3(0.03f, -0.022f, -0.123f), new Vector3(0.054f, -0.024f, -0.131f), new Vector3(0.136f, -0.037f, -0.102f), new Vector3(0.095f, -0.011f, -0.13f), new Vector3(-0.061f, -0.02f, -0.118f), new Vector3(-0.044f, 0.043f, -0.154f), new Vector3(-0.079f, 0.011f, -0.114f), new Vector3(-0.081f, 0.011f, -0.161f), new Vector3(-0.117f, 0.051f, -0.122f), new Vector3(-0.076f, 0.07f, -0.13f), new Vector3(0.021f, 0.009f, -0.164f), new Vector3(-0.005f, 0.053f, -0.171f), new Vector3(-0.028f, 0.079f, -0.12f), new Vector3(0.02f, 0.087f, -0.147f), new Vector3(0.081f, 0.029f, -0.142f), new Vector3(0.138f, 0.014f, -0.099f), new Vector3(-0.021f, 0.16f, -0.09f), new Vector3(-0.068f, 0.224f, -0.036f), new Vector3(-0.049f, 0.192f, -0.077f), new Vector3(-0.024f, 0.221f, -0.048f), new Vector3(0.019f, 0.153f, -0.115f), new Vector3(0.05f, 0.127f, -0.114f), new Vector3(0.002f, 0.202f, -0.069f), new Vector3(-0.023f, 0.171f, -0.021f), new Vector3(0.049f, 0.187f, -0.089f), new Vector3(0.06f, 0.165f, -0.097f), new Vector3(0.037f, 0.155f, -0.055f), new Vector3(0.104f, 0.201f, -0.049f), new Vector3(0.069f, 0.226f, -0.048f), new Vector3(0.009f, 0.12f, -0.078f), new Vector3(0.085f, -0.087f, -0.019f), new Vector3(0.123f, -0.093f, -0.028f), new Vector3(0.152f, -0.077f, -0.065f), new Vector3(0.146f, -0.12f, -0.001f), new Vector3(0.159f, -0.101f, 0.022f), new Vector3(0.169f, -0.08f, -0.001f), new Vector3(0.171f, -0.057f, -0.032f), new Vector3(0.163f, -0.003f, -0.064f), new Vector3(0.199f, -0.036f, 0.036f), new Vector3(0.203f, -0.042f, 0.071f), new Vector3(0.225f, 0.005f, 0.086f), new Vector3(0.234f, 0.031f, 0.047f), new Vector3(0.2f, -0.004f, -0.004f), new Vector3(0.218f, 0.068f, 0.006f), new Vector3(0.217f, 0.047f, 0.052f), new Vector3(0.182f, 0.028f, -0.041f), new Vector3(0.168f, 0.081f, -0.059f), new Vector3(0.193f, 0.123f, -0.016f), new Vector3(0.16f, 0.165f, -0.029f), new Vector3(0.207f, 0.091f, 0.086f), new Vector3(0.21f, 0.099f, 0.037f), new Vector3(0.216f, 0.046f, 0.093f), new Vector3(0.181f, 0.147f, 0.081f), new Vector3(0.165f, 0.159f, 0.103f), new Vector3(0.138f, 0.194f, 0.062f), new Vector3(0.1f, 0.22f, 0.023f), new Vector3(0.163f, 0.169f, 0.013f), new Vector3(0.115f, 0.209f, -0.004f), new Vector3(0.037f, 0.257f, 0.072f), new Vector3(0.054f, 0.258f, 0.013f), new Vector3(0.028f, 0.241f, -0.028f), new Vector3(0.061f, 0.187f, -0.025f), new Vector3(0.006f, 0.207f, 0.021f), new Vector3(0.017f, 0.271f, 0.008f), new Vector3(0.193f, 0.197f, 0.181f), new Vector3(0.194f, 0.133f, 0.036f), new Vector3(0.12f, 0.127f, -0.087f), new Vector3(0.085f, 0.086f, -0.124f), new Vector3(0.104f, 0.088f, -0.136f), new Vector3(0.103f, 0.05f, -0.145f), new Vector3(0.136f, 0.115f, -0.1f), new Vector3(0.176f, 0.072f, -0.081f), new Vector3(0.176f, 0.031f, -0.091f), new Vector3(0.151f, 0.036f, -0.116f), new Vector3(0.121f, 0.03f, -0.138f) };
    public float helmetPointRadius = 0.035f;
    [Tooltip("While the sword is raised (source frames, smooth in / out) the hands are moved by this offset in character space (x right, y up, z forward) to keep the arms off the helmet.")]
    public Vector3 raisedHandsOffset = new Vector3(0f, -0.08f, 0.05f);
    public Vector2 raisedIn = new Vector2(8f, 16f), raisedOut = new Vector2(63f, 70f);
    [Tooltip("While rising from the kneel (source frames) the hands are moved by this offset (character space): the sword leaves the ground earlier and the left fist keeps reaching the hilt.")]
    public Vector3 riseHandsOffset = new Vector3(0f, 0.08f, 0f);
    public Vector2 riseIn = new Vector2(104f, 108f), riseOut = new Vector2(115f, 122f);
    [Tooltip("After the impact the blade edge rests on the ground (source frames, smooth in / out); nothing goes below the ground in any frame.")]
    public Vector2 contactIn = new Vector2(69f, 72f), contactOut = new Vector2(104f, 112f);
    public float groundClearance = 0.02f, fistGroundClearance = 0.06f, groundRestMax = 25f;
    [Tooltip("Blade turned around its own axis while it rests on the ground (degrees, 0 = edge down as in the clip): a flatter blade needs the hands lifted less.")]
    public float contactRoll = 40f;
    [Tooltip("Wind-up: the Mixamo clip lowers the blade behind the back (through the knight's pauldrons, back and helmet crest). In this window (source frames) the hands and the sword keep the raised pose of holdCaptureFrame, relative to the chest; the body still winds up.")]
    public Vector2 windupIn = new Vector2(40f, 44f), windupOut = new Vector2(62f, 70f);
    public float holdCaptureFrame = 38f;
    [Tooltip("Fists (radius) and guard pushed away from the helmet points, at most this fast (m/s).")]
    public float handRadius = 0.06f, pushSpeed = 0f;
    [Tooltip("Head and neck keep their pose of holdCaptureFrame (relative to the chest) in this window: the clip tilts the head back towards the raised hands and then bows it into the swing, which puts the big helmet crest on the guard.")]
    public Vector2 headHoldIn = new Vector2(40f, 44f), headHoldOut = new Vector2(70f, 76f);
    [Tooltip("While the sword is raised / held (raised window), the blade is pitched forward around the right fist by this angle (character right axis), clearing the helmet crest.")]
    public float raisedTilt = 35f;
    [Tooltip("The sword turns around the right fist (up to leftAssistMax) when the left fist could not reach its grip (fraction of the arm length).")]
    public float leftReach = 0.93f, leftAssistMax = 30f, leftAssistSpeed = 150f;
    [Tooltip("Toes bent up so they rest on the ground instead of going into it (clearance of the toe-end bone).")]
    public float toeClearance = 0.11f, toeMax = 60f;
    public Vector2 toeIn = new Vector2(64f, 70f), toeOut = new Vector2(108f, 118f);

    [Header("First-person slam (camera space: x right, y up, z forward; per SOURCE frame)")]
    public float[] fpKeyFrame = { 0f, 7f, 20f, 40f, 55f, 62f, 66f, 69f, 72.5f, 76f, 103f, 124f };
    public Vector3[] fpKeyFist = { new Vector3(0.15f, -0.05f, 0.38f), new Vector3(0.15f, -0.09f, 0.37f), new Vector3(0.08f, 0.14f, 0.36f), new Vector3(0.08f, 0.15f, 0.36f), new Vector3(0.06f, 0.13f, 0.35f), new Vector3(0.06f, 0.14f, 0.36f), new Vector3(0.04f, 0.12f, 0.42f), new Vector3(0.07f, 0.00f, 0.46f), new Vector3(0.10f, -0.16f, 0.40f), new Vector3(0.10f, -0.18f, 0.40f), new Vector3(0.10f, -0.17f, 0.40f), new Vector3(0.15f, -0.05f, 0.38f) };
    public Vector3[] fpKeyBlade = { new Vector3(-0.65f, 0.50f, 0.55f), new Vector3(-0.65f, 0.50f, 0.55f), new Vector3(-0.25f, 0.92f, -0.20f), new Vector3(-0.25f, 0.92f, -0.22f), new Vector3(-0.15f, 0.80f, -0.50f), new Vector3(-0.12f, 0.88f, -0.40f), new Vector3(-0.08f, 0.98f, 0.15f), new Vector3(-0.45f, 0.40f, 0.80f), new Vector3(-0.70f, -0.38f, 0.60f), new Vector3(-0.70f, -0.41f, 0.58f), new Vector3(-0.70f, -0.40f, 0.59f), new Vector3(-0.65f, 0.50f, 0.55f) };
    public float[] fpKeyRoll = { 35f, 35f, 60f, 60f, 70f, 70f, 60f, 35f, 10f, 10f, 10f, 35f };
    public float fpMinEyeDistance = 0.22f;
    public float fpHandRollMax = 60f, fpElbowStay = 0.3f;
    [Range(0f, 1f)] public float fpTorsoIdle = 1f;
    [Range(0.5f, 0.95f)] public float fpReach = 0.85f;

    // results (read by the test probes)
    public float SpecialWeight { get; private set; }
    public float SpecialFrame { get; private set; }     // derived clip frame, -1 when not playing
    public float SourceFrame { get; private set; }      // Casting frame, -1 when not playing
    public bool ImpactThisFrame { get; private set; }   // true on the frame the impact frame is crossed
    public int Impacts { get; private set; }
    public ArmIK.Result LeftResult { get; private set; }
    public float AvoidTurn { get; private set; }
    public Quaternion LiveAvoidInForearm { get; private set; }
    public float GroundTurn { get; private set; }
    public float GroundLift { get; private set; }
    public float ContactWeight { get; private set; }
    public float RaisedWeight { get; private set; }
    public float LeftAssist { get; private set; }
    public float ToeTurn { get; private set; }
    public float WindupWeight { get; private set; }
    public float HandPush { get; private set; }
    public float HeadHoldWeight { get; private set; }
    public float FpSpecialWeight { get; private set; }
    public float FpSourceFrame { get; private set; }
    public Vector3 FpPathFist { get; private set; }     // camera space: designed fist / placed fist (after eye and reach limits)
    public Vector3 FpPlacedFist { get; private set; }

    Animator an; Transform root, head, hips, neck;
    Transform[] arm = new Transform[6]; Quaternion[] animArm = new Quaternion[6];
    Transform rMid, rIdx, rLit, lMid, lIdx, lLit, rToe, rToeEnd, lToe, lToeEnd; Vector3[] helmetWorld;
    Transform chest; Vector3 heldFist; Quaternion heldRot = Quaternion.identity; float assistNow; Vector3 pushNow; Quaternion heldNeck = Quaternion.identity, heldHead = Quaternion.identity;
    Quaternion avoidQ = Quaternion.identity; float prevSource = -1f, markerTimer; Transform marker;
    Animator cAn; Transform cRoot, cRU, cRL, cRH, cLU, cLL, cLH, cRMid, cRIdx, cRLit, cLMid, cLIdx, cLLit, cNeck; Transform[] cTorso; Quaternion[] cTorsoRef; bool cRefSet;
    bool ready;

    void Start()
    {
        if (grip == null || grip.animator == null || grip.sword == null) { Debug.LogWarning("[GreatSwordSpecialTest] Missing references.", this); enabled = false; return; }
        an = grip.animator; root = an.transform;
        Transform B(HumanBodyBones b) => an.GetBoneTransform(b);
        head = B(HumanBodyBones.Head); hips = B(HumanBodyBones.Hips); neck = B(HumanBodyBones.Neck);
        arm[0] = B(HumanBodyBones.RightUpperArm); arm[1] = B(HumanBodyBones.RightLowerArm); arm[2] = B(HumanBodyBones.RightHand);
        arm[3] = B(HumanBodyBones.LeftUpperArm); arm[4] = B(HumanBodyBones.LeftLowerArm); arm[5] = B(HumanBodyBones.LeftHand);
        rMid = B(HumanBodyBones.RightMiddleProximal); rIdx = B(HumanBodyBones.RightIndexProximal); rLit = B(HumanBodyBones.RightLittleProximal);
        lMid = B(HumanBodyBones.LeftMiddleProximal); lIdx = B(HumanBodyBones.LeftIndexProximal); lLit = B(HumanBodyBones.LeftLittleProximal);
        chest = B(HumanBodyBones.UpperChest) != null ? B(HumanBodyBones.UpperChest) : B(HumanBodyBones.Chest);
        rToe = B(HumanBodyBones.RightToes); lToe = B(HumanBodyBones.LeftToes);
        rToeEnd = rToe != null && rToe.childCount > 0 ? rToe.GetChild(0) : null; lToeEnd = lToe != null && lToe.childCount > 0 ? lToe.GetChild(0) : null;
        gameObject.AddComponent<GreatSwordSpecialBefore>().owner = this;
        gameObject.AddComponent<GreatSwordSpecialAfterFirstPerson>().owner = this;
        // Debug marker only (see GreatSwordAttackTest: the shader is stripped from player builds).
        if (showImpactMarker && Shader.Find("Universal Render Pipeline/Unlit") != null)
        {   // flat disc on the ground, visual only (no collider)
            var m = GameObject.CreatePrimitive(PrimitiveType.Cylinder); m.name = "Impacto especial (marcador visual)"; m.hideFlags = HideFlags.DontSave;
            Destroy(m.GetComponent<Collider>()); m.transform.localScale = new Vector3(0.6f, 0.004f, 0.6f);
            var r = m.GetComponent<Renderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(1f, 0.35f, 0.05f) };
            marker = m.transform; m.SetActive(false);
        }
        ready = true;
    }

    void OnDestroy() { if (marker) Destroy(marker.gameObject); }

    /// <summary>False: the test keys / mouse are ignored (remote player in the multiplayer preparation).</summary>
    [System.NonSerialized] public bool readInput = true;

    void Update()
    {
        if (!ready || !readInput) return;
        var kb = Keyboard.current; var mouse = Mouse.current;
        if ((mouse != null && mouse.rightButton.wasPressedThisFrame) || (kb != null && kb.eKey.wasPressedThisFrame)) Special();
    }

    /// <summary>Starts the special attack (test input; public for the probes). Only from Idle / Run (not during another attack).</summary>
    public void Special()
    {
        if (!InLocomotion(an)) return;
        an.SetTrigger(specialTrigger);
        var copy = CopyAnimator(); if (copy != null) copy.SetTrigger(specialTrigger);
    }

    /// <summary>2026-12-12: the charge was cancelled (the player moved): back to Idle / Run at once, on the copy too.</summary>
    public void CancelSpecial()
    {
        if (an == null) return;
        an.ResetTrigger(specialTrigger);
        if (Weight(an, 0, specialState, out _) > 0f) an.CrossFade(an.GetFloat(grip.speedParam) > 0.5f ? "Run" : "Idle", 0.12f, 0);
        var copy = CopyAnimator();
        if (copy != null) { copy.ResetTrigger(specialTrigger); if (Weight(copy, 0, specialState, out _) > 0f) copy.CrossFade("Idle", 0.12f, 0); }
        if (marker) marker.gameObject.SetActive(false);
    }

    static bool InLocomotion(Animator a)
    {
        var cur = a.GetCurrentAnimatorStateInfo(0);
        if (a.IsInTransition(0)) { var nxt = a.GetNextAnimatorStateInfo(0); return (nxt.IsName("Idle") || nxt.IsName("Run")) && (cur.IsName("Idle") || cur.IsName("Run")); }
        return cur.IsName("Idle") || cur.IsName("Run");
    }

    Animator CopyAnimator() => firstPerson != null && firstPerson.Ready ? firstPerson.CopyAnimator : null;

    // ---------- order 291: animated pose, before GreatSwordGripTest ----------
    internal void BeforeHolds()
    {
        if (!ready) return;
        for (int i = 0; i < 6; i++) animArm[i] = arm[i].localRotation;
        var copy = CopyAnimator();
        if (copy != null)
        {
            if (cAn != copy) BindCopy(copy);
            var ci = copy.GetCurrentAnimatorStateInfo(0);
            if (ci.IsName("Idle") && !copy.IsInTransition(0)) { for (int i = 0; i < cTorso.Length; i++) if (cTorso[i]) cTorsoRef[i] = cTorso[i].localRotation; cRefSet = true; }
        }
        // a normal-attack click during the slam must not stay queued until the slam ends
        if (Weight(an, 0, specialState, out _) > 0f) { an.ResetTrigger(attackTrigger); if (copy != null) copy.ResetTrigger(attackTrigger); }
    }

    void BindCopy(Animator copy)
    {
        cAn = copy; cRoot = copy.transform;
        Transform C(HumanBodyBones b) => copy.GetBoneTransform(b);
        cNeck = C(HumanBodyBones.Neck);
        cTorso = new[] { C(HumanBodyBones.Hips), C(HumanBodyBones.Spine), C(HumanBodyBones.Chest), C(HumanBodyBones.UpperChest), C(HumanBodyBones.Neck), C(HumanBodyBones.LeftShoulder), C(HumanBodyBones.RightShoulder) };
        cTorsoRef = new Quaternion[cTorso.Length];
        cRU = C(HumanBodyBones.RightUpperArm); cRL = C(HumanBodyBones.RightLowerArm); cRH = C(HumanBodyBones.RightHand);
        cLU = C(HumanBodyBones.LeftUpperArm); cLL = C(HumanBodyBones.LeftLowerArm); cLH = C(HumanBodyBones.LeftHand);
        cRMid = C(HumanBodyBones.RightMiddleProximal); cRIdx = C(HumanBodyBones.RightIndexProximal); cRLit = C(HumanBodyBones.RightLittleProximal);
        cLMid = C(HumanBodyBones.LeftMiddleProximal); cLIdx = C(HumanBodyBones.LeftIndexProximal); cLLit = C(HumanBodyBones.LeftLittleProximal);
    }

    static float Weight(Animator a, int layer, string state, out float t)
    {
        t = 0f; var cur = a.GetCurrentAnimatorStateInfo(layer);
        if (a.IsInTransition(layer))
        {
            var nxt = a.GetNextAnimatorStateInfo(layer); float p = a.GetAnimatorTransitionInfo(layer).normalizedTime;
            if (nxt.IsName(state)) { t = nxt.normalizedTime; return p; }
            if (cur.IsName(state)) { t = cur.normalizedTime; return 1f - p; }
            return 0f;
        }
        if (cur.IsName(state)) { t = cur.normalizedTime; return 1f; }
        return 0f;
    }

    /// <summary>Source (Casting) frame for a normalized time of the derived clip.</summary>
    public float ToSource(float normalizedTime)
    {
        float f = Mathf.Clamp01(normalizedTime) * (sourceFramePerFrame.Length - 1); int i = Mathf.Min(Mathf.FloorToInt(f), sourceFramePerFrame.Length - 2);
        return Mathf.Lerp(sourceFramePerFrame[i], sourceFramePerFrame[i + 1], f - i);
    }

    /// <summary>Derived clip frame of a source frame (for reports).</summary>
    public float ToDerived(float source)
    {
        for (int i = 1; i < sourceFramePerFrame.Length; i++) if (sourceFramePerFrame[i] >= source) return i - 1 + Mathf.InverseLerp(sourceFramePerFrame[i - 1], sourceFramePerFrame[i], source);
        return sourceFramePerFrame.Length - 1;
    }

    // ---------- order 315: third-person slam hold ----------
    void LateUpdate()
    {
        if (!ready) return;
        float a = Weight(an, 0, specialState, out float t);
        SpecialWeight = a; ImpactThisFrame = false;
        if (marker) { markerTimer -= Time.deltaTime; if (markerTimer <= 0f) marker.gameObject.SetActive(false); }
        if (a <= 0f) { SpecialFrame = -1f; SourceFrame = -1f; prevSource = -1f; avoidQ = Quaternion.identity; assistNow = 0f; pushNow = Vector3.zero; return; }
        SpecialFrame = Mathf.Clamp01(t) * (sourceFramePerFrame.Length - 1);
        SourceFrame = ToSource(t);
        ApplySlamHold(a, SourceFrame);
        if (prevSource >= 0f && prevSource < impactSourceFrame && SourceFrame >= impactSourceFrame)
        {
            ImpactThisFrame = true; Impacts++;
            if (marker)
            {
                var tip = grip.sword.TransformPoint(new Vector3(0f, 0f, 0.6f));
                marker.position = new Vector3(tip.x, root.position.y + 0.003f, tip.z); markerTimer = impactMarkerTime; marker.gameObject.SetActive(true);
            }
        }
        prevSource = SourceFrame;
    }

    /// <summary>Smooth 0..1..0 weight over source frames: rises in (in.x..in.y), falls in (out.x..out.y).</summary>
    static float Window(float f, Vector2 inn, Vector2 outt) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(inn.x, inn.y, f)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(outt.x, outt.y, f)));

    /// <summary>Third-person slam hold on the current (animated + grip) pose; public for the probes.</summary>
    public void ApplySlamHold(float a, float frame)
    {
        var sw = grip.sword;
        var holdPos = sw.position; var holdRot = sw.rotation;
        for (int i = 0; i < 6; i++) arm[i].localRotation = Quaternion.Slerp(arm[i].localRotation, animArm[i], a);
        if (frame <= holdCaptureFrame) { heldNeck = neck.localRotation; heldHead = head.localRotation; }
        HeadHoldWeight = Window(frame, headHoldIn, headHoldOut) * a;
        if (HeadHoldWeight > 0f) { neck.localRotation = Quaternion.Slerp(neck.localRotation, heldNeck, HeadHoldWeight); head.localRotation = Quaternion.Slerp(head.localRotation, heldHead, HeadHoldWeight); }
        var axisInHand = Sample(hiltAxisPerFrame, frame).normalized;
        var widthInHand = Quaternion.AngleAxis(grip.bladeRollIdle, axisInHand) * Vector3.ProjectOnPlane(Vector3.right, axisInHand).normalized;
        var rBasis = GreatSwordGripTest.HandBasis(arm[2], rMid, rIdx, rLit);
        var gripRot = Quaternion.LookRotation(rBasis * axisInHand, rBasis * widthInHand);
        var animFist = arm[2].position + rBasis * grip.fistCentreInHand;
        // while the sword is raised the hands are moved forward / up (arms off the big helmet)
        RaisedWeight = Window(frame, raisedIn, raisedOut);
        var fist = animFist + root.TransformVector(raisedHandsOffset) * (RaisedWeight * a) + root.TransformVector(riseHandsOffset) * (Window(frame, riseIn, riseOut) * a);
        var placeRot = Quaternion.AngleAxis(raisedTilt * RaisedWeight * a, root.right) * gripRot;
        if (frame <= holdCaptureFrame) { heldFist = chest.InverseTransformPoint(fist); heldRot = Quaternion.Inverse(chest.rotation) * placeRot; }
        WindupWeight = Window(frame, windupIn, windupOut);
        if (WindupWeight > 0f)
        {   // in an arc around the shoulders (as an arm moves), not in a straight line through the helmet
            var sc = Vector3.Lerp(arm[0].position, arm[3].position, 0.5f); var from = fist - sc; var to = chest.TransformPoint(heldFist) - sc;
            fist = sc + Vector3.Slerp(from.normalized, to.normalized, WindupWeight) * Mathf.Lerp(from.magnitude, to.magnitude, WindupWeight);
            placeRot = Quaternion.Slerp(placeRot, chest.rotation * heldRot, WindupWeight);
        }
        var atkRot = placeRot;
        // left reach: the sword turns around the right fist towards the left shoulder when the left fist cannot reach its grip (smoothed)
        {
            float reachL = ((arm[4].position - arm[3].position).magnitude + (arm[5].position - arm[4].position).magnitude) * leftReach;
            float need = 0f; var axisL = Vector3.zero; var test = atkRot;
            for (int k = 0; k < 15 && need < leftAssistMax; k++)
            {
                var gripPt = fist + test * new Vector3(0f, 0f, grip.leftGripZ - grip.rightGripZ);
                var wristGuess = gripPt - (gripPt - arm[3].position).normalized * grip.fistCentreInHand.x;
                if ((wristGuess - arm[3].position).magnitude <= reachL) break;
                var axis = Vector3.Cross(gripPt - fist, arm[3].position - gripPt); if (axis.sqrMagnitude < 1e-8f) break;
                if (k == 0) axisL = axis.normalized;
                test = Quaternion.AngleAxis(2f, axis.normalized) * test; need += 2f;
            }
            if (need <= 0f) { var gp = fist + atkRot * new Vector3(0f, 0f, grip.leftGripZ - grip.rightGripZ); axisL = Vector3.Cross(gp - fist, arm[3].position - gp).normalized; }
            assistNow = Mathf.MoveTowards(assistNow, need, leftAssistSpeed * Time.deltaTime);
            LeftAssist = assistNow;
            if (assistNow > 0f && axisL.sqrMagnitude > 0.5f) atkRot = Quaternion.AngleAxis(assistNow, axisL) * atkRot;
        }
        // ground: after the impact the blade edge rests on the ground (tip pitched down to it); nothing goes below it
        float ground = root.position.y; GroundTurn = 0f; GroundLift = 0f;
        ContactWeight = Window(frame, contactIn, contactOut);
        if (ContactWeight > 0f)
        {
            var dir = atkRot * Vector3.forward; float tipLow = LowestSwordPoint(fist, atkRot, true);
            float above = tipLow - (ground + groundClearance);
            var lateral = Vector3.Cross(dir, Vector3.up);
            if (contactRoll != 0f) atkRot = Quaternion.AngleAxis(contactRoll * ContactWeight, dir) * atkRot;
            if (above > 0f && lateral.sqrMagnitude > 1e-6f)
            {
                float lever = Mathf.Max(0.2f, 0.74f - grip.rightGripZ);
                float down = Mathf.Min(groundRestMax, Mathf.Asin(Mathf.Clamp01(above / lever)) * Mathf.Rad2Deg) * ContactWeight;
                atkRot = Quaternion.AngleAxis(-down, lateral.normalized) * atkRot; GroundTurn = -down;
            }
        }
        for (int k = 0; k < 6; k++)
        {   // blade below the ground: turned up around the fist (the slam stops on the ground)
            var dir = atkRot * Vector3.forward; float low = LowestSwordPoint(fist, atkRot, true);
            if (low >= ground + groundClearance) break;
            var lateral = Vector3.Cross(dir, Vector3.up); if (lateral.sqrMagnitude < 1e-6f) break;
            float need = Mathf.Asin(Mathf.Clamp01((ground + groundClearance - low) / Mathf.Max(0.2f, 0.74f - grip.rightGripZ))) * Mathf.Rad2Deg;
            float ang = Mathf.Max(0.5f, need * 1.05f); atkRot = Quaternion.AngleAxis(ang, lateral.normalized) * atkRot; GroundTurn += ang;
        }
        {   // hilt, guard, pommel and both fists above the ground: the hands are lifted
            float low = LowestSwordPoint(fist, atkRot, false) - (ground + groundClearance);
            var lFistGuess = fist + atkRot * Vector3.forward * (grip.leftGripZ - grip.rightGripZ);
            low = Mathf.Min(low, fist.y - (ground + fistGroundClearance), lFistGuess.y - (ground + fistGroundClearance));
            if (low < 0f) { GroundLift = -low; fist += Vector3.up * GroundLift; }
        }
        // anticipated turn from the calibrated table (forearm space), then the live check on top of it
        var tableQ = Quaternion.identity;
        if (avoidPerFrame != null && avoidPerFrame.Length > 0) { var q = Sample(avoidPerFrame, frame); tableQ = arm[1].rotation * q * Quaternion.Inverse(arm[1].rotation); }
        atkRot = tableQ * atkRot; var withTable = atkRot; float used = 0f;
        var spineA = hips.position + (neck.position - hips.position) * 0.15f; var spineB = Vector3.Lerp(hips.position, neck.position, 0.85f);
        if (helmetWorld == null || helmetWorld.Length != helmetPoints.Length) helmetWorld = new Vector3[helmetPoints.Length];
        for (int i = 0; i < helmetPoints.Length; i++) helmetWorld[i] = head.TransformPoint(helmetPoints[i]);
        for (int k = 0; k < 18 && used < avoidMax; k++)
        {
            float worst = 0f; Vector3 worstPt = Vector3.zero, worstAway = Vector3.zero;
            var dir = atkRot * Vector3.forward; var wid = atkRot * Vector3.up;
            var g = fist + dir * (0.17f - grip.rightGripZ);
            var b0 = fist + dir * (0.22f - grip.rightGripZ); var b1 = fist + dir * (0.70f - grip.rightGripZ);
            var parts = new (Vector3 a, Vector3 b, float r)[] { (b0, fist + dir * (0.74f - grip.rightGripZ), 0.04f), (b0 + wid * 0.055f, b1 + wid * 0.03f, 0.035f), (b0 - wid * 0.055f, b1 - wid * 0.03f, 0.035f), (g - wid * 0.155f, g + wid * 0.155f, 0.03f) };
            var obstacles = new (Vector3 a, Vector3 b, float r)[] {
                (arm[1].position, Vector3.Lerp(arm[1].position, arm[2].position, 0.8f), armRadius), (arm[0].position, arm[1].position, armRadius),
                (arm[4].position, Vector3.Lerp(arm[4].position, arm[5].position, 0.8f), armRadius), (arm[3].position, arm[4].position, armRadius),
                (spineA, spineB, torsoRadius) };
            foreach (var pt in parts)
            {
                foreach (var ob in obstacles)
                {
                    ClosestPoints(pt.a, pt.b, ob.a, ob.b, out var sp, out var op);
                    float pen = pt.r + ob.r + avoidClearance - (sp - op).magnitude;
                    if (pen > worst) { worst = pen; worstPt = sp; worstAway = sp - op; }
                }
                var seg = pt.b - pt.a; float len2 = seg.sqrMagnitude;
                foreach (var hp in helmetWorld)
                {
                    var sp = pt.a + seg * Mathf.Clamp01(Vector3.Dot(hp - pt.a, seg) / len2);
                    float pen = pt.r + helmetPointRadius + avoidClearance - (sp - hp).magnitude;
                    if (pen > worst) { worst = pen; worstPt = sp; worstAway = sp - hp; }
                }
            }
            if (worst <= 0f) break;
            var axis = Vector3.Cross(worstPt - fist, worstAway); if (axis.sqrMagnitude < 1e-10f) break;
            atkRot = Quaternion.AngleAxis(3f, axis.normalized) * atkRot; used += 3f;
        }
        var live = atkRot * Quaternion.Inverse(withTable);
        LiveAvoidInForearm = Quaternion.Inverse(arm[1].rotation) * (live * tableQ) * arm[1].rotation;
        avoidQ = Quaternion.RotateTowards(avoidQ, live, avoidSpeed * Time.deltaTime);
        atkRot = avoidQ * withTable; AvoidTurn = Quaternion.Angle(Quaternion.identity, avoidQ * tableQ);
        for (int k = 0; k < 6; k++)
        {   // again after the avoidance turn
            var dir = atkRot * Vector3.forward; float low = LowestSwordPoint(fist, atkRot, true);
            if (low >= ground + groundClearance) break;
            var lateral = Vector3.Cross(dir, Vector3.up); if (lateral.sqrMagnitude < 1e-6f) break;
            float need = Mathf.Asin(Mathf.Clamp01((ground + groundClearance - low) / Mathf.Max(0.2f, 0.74f - grip.rightGripZ))) * Mathf.Rad2Deg;
            float ang = Mathf.Max(0.5f, need * 1.05f); atkRot = Quaternion.AngleAxis(ang, lateral.normalized) * atkRot; GroundTurn += ang;
        }
        // hands and guard off the helmet: the fists are moved away from it (turning around the fist cannot move the guard)
        {
            var want = Vector3.zero; var probe = fist;
            for (int it = 0; it < 4; it++)
            {
                var dir = atkRot * Vector3.forward; var wid = atkRot * Vector3.up; var g = probe + dir * (0.17f - grip.rightGripZ);
                var lf = probe + dir * (grip.leftGripZ - grip.rightGripZ);
                var parts = new (Vector3 a, Vector3 b, float r)[] { (g - wid * 0.155f, g + wid * 0.155f, 0.03f), (lf, probe, handRadius), (probe, g, 0.035f) };
                float worst = 0f; Vector3 away = Vector3.zero;
                foreach (var pt in parts)
                {
                    var seg = pt.b - pt.a; float len2 = Mathf.Max(1e-8f, seg.sqrMagnitude);
                    foreach (var hp in helmetWorld)
                    {
                        var sp = pt.a + seg * Mathf.Clamp01(Vector3.Dot(hp - pt.a, seg) / len2);
                        float pen = pt.r + helmetPointRadius + avoidClearance - (sp - hp).magnitude;
                        if (pen > worst) { worst = pen; away = (sp - hp).normalized; }
                    }
                }
                if (worst <= 0f) break;
                probe += away * worst; want = probe - fist;
            }
            pushNow = Vector3.MoveTowards(pushNow, want, pushSpeed * Time.deltaTime);   // gradual (no jolt)
            HandPush = pushNow.magnitude;
            fist += pushNow * a;
        }
        var atkPos = fist - atkRot * new Vector3(0f, 0f, grip.rightGripZ);
        var rot = Quaternion.Slerp(holdRot, atkRot, a); var pos = Vector3.Lerp(holdPos, atkPos, a);
        var handInSword = Quaternion.Inverse(gripRot) * arm[2].rotation;
        sw.SetPositionAndRotation(pos, rot);
        var wantFist = sw.TransformPoint(new Vector3(0f, 0f, grip.rightGripZ));
        var newHandRot = rot * handInSword; var newHandPos = wantFist + (newHandRot * Quaternion.Inverse(arm[2].rotation)) * (arm[2].position - animFist);
        var rHint = (arm[1].position - Vector3.Lerp(arm[0].position, arm[2].position, 0.5f)).normalized;
        if ((newHandPos - arm[2].position).sqrMagnitude > 1e-8f || Quaternion.Angle(newHandRot, arm[2].rotation) > 0.05f)
            ArmIK.SolveArm(arm[0], arm[1], arm[2], newHandPos, newHandRot, rHint, 1f);
        // left fist on the hilt
        var rB = GreatSwordGripTest.HandBasis(arm[2], rMid, rIdx, rLit);
        var lBasis = rB * Sample(leftHandPerFrame, frame);
        var hilt = sw.forward; var target = sw.TransformPoint(new Vector3(0f, 0f, grip.leftGripZ));
        var lFrame = GreatSwordGripTest.HandBasis(arm[5], lMid, lIdx, lLit);
        if (leftAutoRollMax > 0f)
        {
            var fore = Vector3.ProjectOnPlane(target - arm[4].position, hilt); var fingers = Vector3.ProjectOnPlane(lBasis * Vector3.right, hilt);
            if (fore.sqrMagnitude > 1e-6f && fingers.sqrMagnitude > 1e-6f) lBasis = Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(fingers, fore, hilt), -leftAutoRollMax, leftAutoRollMax), hilt) * lBasis;
        }
        var lRot = Quaternion.Slerp(arm[5].rotation, lBasis * (Quaternion.Inverse(lFrame) * arm[5].rotation), leftWrap);
        var lPos = target - lRot * (Quaternion.Inverse(arm[5].rotation) * (lFrame * grip.fistCentreInHand));
        var lHint = arm[4].position - Vector3.Lerp(arm[3].position, arm[5].position, 0.5f);
        if (leftElbowSearch > 0f) lHint = Vector3.Slerp(lHint.normalized, SquareElbow(arm[3], arm[4], arm[5], lPos, hilt, lHint, -root.right, hips.position, neck.position, elbowSearchStay, elbowSearchTorso), leftElbowSearch);
        LeftResult = ArmIK.SolveArm(arm[3], arm[4], arm[5], lPos, lRot, lHint, 1f);
        // toes: the kneeling foot rests on its toes, which bend up instead of going into the ground
        ToeTurn = 0f;
        foreach (var (toe, end) in new[] { (rToe, rToeEnd), (lToe, lToeEnd) })
        {
            if (toe == null || end == null) continue;
            var lever = end.position - toe.position; float deficit = ground + toeClearance - end.position.y;
            if (deficit <= 0f || lever.sqrMagnitude < 1e-6f) continue;
            var lateral = Vector3.Cross(lever, Vector3.up); if (lateral.sqrMagnitude < 1e-8f) continue;
            float ang = Mathf.Min(toeMax, Mathf.Asin(Mathf.Clamp01(deficit / lever.magnitude)) * Mathf.Rad2Deg * 1.1f) * a * Window(frame, toeIn, toeOut);
            toe.rotation = Quaternion.AngleAxis(ang, lateral.normalized) * toe.rotation; ToeTurn = Mathf.Max(ToeTurn, ang);
        }
    }

    /// <summary>Lowest point of the sword (blade edges and tip; also hilt, guard and pommel when bladeOnly is false) for a fist and rotation.</summary>
    float LowestSwordPoint(Vector3 fist, Quaternion rot, bool bladeOnly)
    {
        float low = float.MaxValue;
        void P(float z, float w) { var p = fist + rot * new Vector3(0f, w, z - grip.rightGripZ); if (p.y < low) low = p.y; }
        foreach (var z in new[] { 0.22f, 0.40f, 0.58f }) { P(z, -0.085f); P(z, 0.085f); }
        P(0.74f, 0f); P(0.70f, -0.04f); P(0.70f, 0.04f);
        if (!bladeOnly) { P(0.17f, -0.155f); P(0.17f, 0.155f); P(-0.16f, 0f); P(0.12f, -0.155f); P(0.12f, 0.155f); }
        return low;
    }

    static void ClosestPoints(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2; float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r), s, t;
        if (a < 1e-9f && e < 1e-9f) { c1 = p1; c2 = p2; return; }
        if (a < 1e-9f) { s = 0f; t = Mathf.Clamp01(f / e); }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e < 1e-9f) { t = 0f; s = Mathf.Clamp01(-c / a); }
            else { float b = Vector3.Dot(d1, d2), den = a * e - b * b; s = den > 1e-9f ? Mathf.Clamp01((b * f - c * e) / den) : 0f; t = (b * s + f) / e; if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); } else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); } }
        }
        c1 = p1 + d1 * s; c2 = p2 + d2 * t;
    }

    static Vector3 Sample(Vector3[] v, float f) { int i = Mathf.Clamp(Mathf.FloorToInt(f), 0, v.Length - 1), j = Mathf.Min(i + 1, v.Length - 1); return Vector3.Slerp(v[i], v[j], f - i); }
    static Quaternion Sample(Quaternion[] v, float f) { int i = Mathf.Clamp(Mathf.FloorToInt(f), 0, v.Length - 1), j = Mathf.Min(i + 1, v.Length - 1); return Quaternion.Slerp(v[i], v[j], f - i); }

    static Vector3 SquareElbow(Transform up, Transform lo, Transform hand, Vector3 wristTarget, Vector3 hilt, Vector3 animatedHint, Vector3 outward, Vector3 spineA, Vector3 spineB, float stay, float torso)
    {
        Vector3 U = up.position; float a = (lo.position - U).magnitude, b = (hand.position - lo.position).magnitude;
        Vector3 toT = wristTarget - U; float d = Mathf.Clamp(toT.magnitude, Mathf.Abs(a - b) + 0.01f, (a + b) * ArmIK.MaxExtension);
        Vector3 ax = toT.normalized; float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f), sinA = Mathf.Sqrt(1f - cosA * cosA);
        Vector3 e1 = Vector3.ProjectOnPlane(animatedHint, ax).normalized; if (e1.sqrMagnitude < 1e-6f) return animatedHint;
        Vector3 e2 = Vector3.Cross(ax, e1), best = e1; float bestCost = float.MaxValue;
        for (int i = 0; i < 36; i++)
        {
            float ang = i * 10f * Mathf.Deg2Rad; Vector3 dir = Mathf.Cos(ang) * e1 + Mathf.Sin(ang) * e2;
            Vector3 elbow = U + ax * (a * cosA) + dir * (a * sinA); Vector3 fore = (U + ax * d - elbow).normalized;
            var sp = spineB - spineA; var onSpine = spineA + sp * Mathf.Clamp01(Vector3.Dot(elbow - spineA, sp) / sp.sqrMagnitude);
            float cost = Mathf.Abs(Vector3.Dot(fore, hilt)) + stay * (1f - Mathf.Cos(ang)) + Mathf.Max(0f, -Vector3.Dot(dir, outward)) + 10f * Mathf.Max(0f, torso - (elbow - onSpine).magnitude);
            if (cost < bestCost) { bestCost = cost; best = dir; }
        }
        return best;
    }

    // ---------- order 340: first-person slam ----------
    /// <summary>First-person sword pose (camera space) at a source frame: Catmull-Rom through the keys (continuous speed, exact keys).</summary>
    public void FpPose(float frame, out Vector3 fist, out Vector3 blade, out float roll)
    {
        int n = fpKeyFrame.Length; int i = 0; while (i < n - 2 && frame > fpKeyFrame[i + 1]) i++;
        float u = Mathf.Clamp01(Mathf.InverseLerp(fpKeyFrame[i], fpKeyFrame[i + 1], frame));
        int i0 = Mathf.Max(0, i - 1), i2 = i + 1, i3 = Mathf.Min(n - 1, i + 2);
        // tangents scaled for non-uniform key spacing (no overshoot at the holds)
        Vector3 CR(Vector3[] k)
        {
            float t0 = fpKeyFrame[i], t1 = fpKeyFrame[i2], dt = t1 - t0;
            Vector3 m1 = i == i0 ? Vector3.zero : (k[i2] - k[i0]) / (fpKeyFrame[i2] - fpKeyFrame[i0]) * dt;
            Vector3 m2 = i2 == i3 ? Vector3.zero : (k[i3] - k[i]) / (fpKeyFrame[i3] - fpKeyFrame[i]) * dt;
            if ((k[i2] - k[i]).sqrMagnitude < 1e-6f) { m1 = Vector3.zero; m2 = Vector3.zero; }
            if (i > 0 && (k[i] - k[i0]).sqrMagnitude < 1e-6f) m1 = Vector3.zero;
            if (i3 != i2 && (k[i3] - k[i2]).sqrMagnitude < 1e-6f) m2 = Vector3.zero;
            float u2 = u * u, u3 = u2 * u;
            return (2 * u3 - 3 * u2 + 1) * k[i] + (u3 - 2 * u2 + u) * m1 + (-2 * u3 + 3 * u2) * k[i2] + (u3 - u2) * m2;
        }
        fist = CR(fpKeyFist); blade = CR(fpKeyBlade).normalized;
        float us = u * u * (3f - 2f * u); roll = Mathf.Lerp(fpKeyRoll[i], fpKeyRoll[i2], us);
    }

    internal void AfterFirstPerson()
    {
        FpSpecialWeight = 0f; FpSourceFrame = -1f;
        if (!ready || firstPerson == null || !firstPerson.Ready || cAn == null || !cRefSet) return;
        float a = Weight(cAn, 0, specialState, out float t); FpSpecialWeight = a;
        if (a <= 0f) return;
        float frame = ToSource(t); FpSourceFrame = frame;
        var cam = firstPerson.firstPersonCamera.transform; var sw = firstPerson.Sword;
        // copy torso kept in its Idle pose (no kneel / twist in the view)
        var neckBefore = cNeck.position;
        for (int i = 0; i < cTorso.Length; i++) if (cTorso[i]) cTorso[i].localRotation = Quaternion.Slerp(cTorso[i].localRotation, cTorsoRef[i], a * fpTorsoIdle);
        // the slam lowers the copy's neck (kneel): it goes back under the camera, where the first-person view was designed
        cRoot.position += Vector3.Lerp(neckBefore, cam.TransformPoint(firstPerson.neckOffset), a) - cNeck.position;
        // camera-space path of this frame, blended in from the first-person Idle pose with the special weight
        FpPose(frame, out var fistC, out var bladeC, out var rollC);
        var widthC = Quaternion.AngleAxis(rollC, bladeC) * Vector3.ProjectOnPlane(Vector3.right, bladeC).normalized;
        var pathRot = cam.rotation * Quaternion.LookRotation(bladeC, widthC);
        var baseRot = sw.rotation; var baseFist = firstPerson.RightHiltPoint;
        var newRot = Quaternion.Slerp(baseRot, pathRot, a);
        var newFist = Vector3.Lerp(baseFist, cam.TransformPoint(fistC), a);
        var swPos = newFist - newRot * new Vector3(0f, 0f, firstPerson.rightGripZ);
        float nearest = float.MaxValue;
        for (int s = 0; s <= 12; s++) nearest = Mathf.Min(nearest, (swPos + newRot * new Vector3(0f, 0f, Mathf.Lerp(-0.16f, 0.74f, s / 12f)) - cam.position).magnitude);
        if (nearest < fpMinEyeDistance) swPos += cam.forward * (fpMinEyeDistance - nearest);
        for (int it = 0; it < 3; it++)
        {
            bool moved = false;
            foreach (var (up, lo, hd, z) in new[] { (cRU, cRL, cRH, firstPerson.rightGripZ), (cLU, cLL, cLH, firstPerson.leftGripZ) })
            {
                float reach = ((lo.position - up.position).magnitude + (hd.position - lo.position).magnitude) * fpReach;
                var gripPt = swPos + newRot * new Vector3(0f, 0f, z);
                var wristGuess = gripPt - (gripPt - up.position).normalized * grip.fistCentreInHand.x;
                var d = wristGuess - up.position; float over = d.magnitude - reach;
                if (over > 0.001f) { swPos -= d.normalized * over; moved = true; }
            }
            if (!moved) break;
        }
        FpPathFist = fistC; FpPlacedFist = cam.InverseTransformPoint(swPos + newRot * new Vector3(0f, 0f, firstPerson.rightGripZ));
        sw.SetPositionAndRotation(swPos, newRot);
        var axisInHand = grip.hiltAxisIdle.normalized;
        var widthInHand = Quaternion.AngleAxis(grip.bladeRollIdle, axisInHand) * Vector3.ProjectOnPlane(Vector3.right, axisInHand).normalized;
        var rBasis = newRot * Quaternion.Inverse(Quaternion.LookRotation(axisInHand, widthInHand));
        var lBasis = rBasis * Quaternion.Euler(grip.leftHandIdle);
        var hilt = newRot * Vector3.forward;
        PlaceCopyHand(cRU, cRL, cRH, cRMid, cRIdx, cRLit, rBasis, firstPerson.RightHiltPoint, Hint(cam, firstPerson.rightElbowOut, 1f), hilt, 1f, cam);
        PlaceCopyHand(cLU, cLL, cLH, cLMid, cLIdx, cLLit, lBasis, firstPerson.LeftHiltPoint, Hint(cam, firstPerson.leftElbowOut, -1f), hilt, -1f, cam);
    }

    Vector3 Hint(Transform cam, float outDeg, float side) => (-cam.up * Mathf.Cos(outDeg * Mathf.Deg2Rad) + cam.right * side * Mathf.Sin(outDeg * Mathf.Deg2Rad) - cam.forward * firstPerson.elbowBack).normalized;

    void PlaceCopyHand(Transform up, Transform lo, Transform hand, Transform mid, Transform idx, Transform lit, Quaternion wantedBasis, Vector3 hiltPoint, Vector3 hint, Vector3 hilt, float side, Transform cam)
    {
        var handInBasis = Quaternion.Inverse(GreatSwordGripTest.HandBasis(hand, mid, idx, lit)) * hand.rotation;
        Vector3 U = up.position; float a = (lo.position - U).magnitude, b = (hand.position - lo.position).magnitude;
        var wrist0 = hiltPoint - wantedBasis * grip.fistCentreInHand;
        Vector3 toT = wrist0 - U; float d = Mathf.Clamp(toT.magnitude, Mathf.Abs(a - b) + 0.01f, (a + b) * ArmIK.MaxExtension);
        Vector3 ax = toT.normalized; float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f), sinA = Mathf.Sqrt(1f - cosA * cosA);
        Vector3 e1 = Vector3.ProjectOnPlane(hint, ax).normalized, e2 = Vector3.Cross(ax, e1);
        Vector3 bestDir = e1; var bestBasis = wantedBasis; float bestCost = float.MaxValue;
        for (int i = 0; i < 36; i++)
        {
            float ang = i * 10f * Mathf.Deg2Rad; Vector3 dir = Mathf.Cos(ang) * e1 + Mathf.Sin(ang) * e2;
            Vector3 elbow = U + ax * (a * cosA) + dir * (a * sinA); Vector3 f = (U + ax * d - elbow).normalized;
            var basis = wantedBasis; var fingers = Vector3.ProjectOnPlane(basis * Vector3.right, hilt); var fp = Vector3.ProjectOnPlane(f, hilt);
            if (fpHandRollMax > 0f && fingers.sqrMagnitude > 1e-6f && fp.sqrMagnitude > 1e-6f) basis = Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(fingers, fp, hilt), -fpHandRollMax, fpHandRollMax), hilt) * basis;
            float cost = Vector3.Angle(f, basis * Vector3.right) / 90f + fpElbowStay * (1f - Mathf.Cos(ang)) + 5f * Mathf.Max(0f, Vector3.Dot(elbow - U, cam.up) - 0.02f) + 2f * Mathf.Max(0f, -Vector3.Dot(dir, cam.right * side));
            if (cost < bestCost) { bestCost = cost; bestDir = dir; bestBasis = basis; }
        }
        var handRot = bestBasis * handInBasis; var handPos = hiltPoint - bestBasis * grip.fistCentreInHand;
        ArmIK.SolveArm(up, lo, hand, handPos, handRot, bestDir, 1f);
    }
}

/// <summary>Runs before GreatSwordGripTest: saves the animated arm pose (added at run time by GreatSwordSpecialTest).</summary>
[DefaultExecutionOrder(291)]
public class GreatSwordSpecialBefore : MonoBehaviour
{
    public GreatSwordSpecialTest owner;
    void LateUpdate() { if (owner) owner.BeforeHolds(); }
}

/// <summary>Runs after the first-person presentation and the normal attack's first person: first-person slam (added at run time).</summary>
[DefaultExecutionOrder(340)]
public class GreatSwordSpecialAfterFirstPerson : MonoBehaviour
{
    public GreatSwordSpecialTest owner;
    void LateUpdate() { if (owner) owner.AfterFirstPerson(); }
}
