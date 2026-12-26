#include <stdio.h>
#include <stddef.h>
#pragma pack(push, 4)
typedef struct {
 int packetId; float gas, brake, fuel; int gear, rpms; float steerAngle, speedKmh, velocity[3], accG[3],
 wheelSlip[4], wheelLoad[4], wheelsPressure[4], wheelAngularSpeed[4], tyreWear[4], tyreDirtyLevel[4], tyreCoreTemperature[4],
 camberRAD[4], suspensionTravel[4], drs, tc, heading, pitch, roll, cgHeight, carDamage[5]; int numberOfTyresOut, pitLimiterOn;
 float abs, kersCharge, kersInput; int autoShifterOn; float rideHeight[2], turboBoost, ballast, airDensity, airTemp, roadTemp,
 localAngularVel[3], finalFF, performanceMeter; int engineBrake, ersRecoveryLevel, ersPowerLevel, ersHeatCharging, ersIsCharging;
 float kersCurrentKJ; int drsAvailable, drsEnabled; float brakeTemp[4], clutch, tyreTempI[4], tyreTempM[4], tyreTempO[4];
 int isAIControlled; float tyreContactPoint[4][3], tyreContactNormal[4][3], tyreContactHeading[4][3], brakeBias, localVelocity[3];
 int P2PActivations, P2PStatus, currentMaxRpm; float mz[4], fx[4], fy[4], slipRatio[4], slipAngle[4]; int tcinAction, absInAction;
} Phys;
#pragma pack(pop)
#define P(m) printf("    public const int %s = %zu;\n", #m, offsetof(Phys, m))
int main(){ printf("internal static class AcPhysicsLayout\n{\n"); P(packetId);P(gas);P(brake);P(gear);P(steerAngle);P(finalFF);P(speedKmh);P(abs);P(tc);P(clutch);P(tcinAction);P(absInAction);
 printf("    public const int MinSize = %zu;\n    public const int GraphicsStatus = 4;\n}\n", sizeof(Phys)); }
