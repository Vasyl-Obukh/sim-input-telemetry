#include <stdio.h>
#include <stddef.h>
/* Project CARS 1 SharedMemory.h (SHARED_MEMORY_VERSION 5), transcribed up to mAntiLockActive. Natural alignment.
   Matches the official SMS header (copy: github.com/mdalda/pcars-api-socket) and CrewChief's PCarsAPIStruct. */
typedef struct { _Bool mIsActive; char mName[64]; float mWorldPosition[3]; float mCurrentLapDistance;
 unsigned mRacePosition, mLapsCompleted, mCurrentLap, mCurrentSector; } ParticipantInfo;
typedef struct {
 unsigned mVersion, mBuildVersionNumber, mGameState, mSessionState, mRaceState;
 int mViewedParticipantIndex, mNumParticipants; ParticipantInfo mParticipantInfo[64];
 float mUnfilteredThrottle, mUnfilteredBrake, mUnfilteredSteering, mUnfilteredClutch;
 char mCarName[64], mCarClassName[64]; unsigned mLapsInEvent; char mTrackLocation[64], mTrackVariation[64]; float mTrackLength;
 _Bool mLapInvalidated; float mTimes[21];
 unsigned mHighestFlagColour, mHighestFlagReason, mPitMode, mPitSchedule, mCarFlags;
 float mOilTempCelsius, mOilPressureKPa, mWaterTempCelsius, mWaterPressureKPa, mFuelPressureKPa, mFuelLevel, mFuelCapacity,
  mSpeed, mRpm, mMaxRPM, mBrake, mThrottle, mClutch, mSteering;
 int mGear, mNumGears; float mOdometerKM; _Bool mAntiLockActive;
} PCars1;
#define P(m, n) printf("    public const int %s = %zu;\n", n, offsetof(PCars1, m))
int main(){ printf("internal static class PCars1Layout\n{\n");
 P(mVersion,"Version");P(mGameState,"GameState");P(mUnfilteredThrottle,"UnfilteredThrottle");P(mUnfilteredBrake,"UnfilteredBrake");
 P(mUnfilteredSteering,"UnfilteredSteering");P(mUnfilteredClutch,"UnfilteredClutch");P(mSpeed,"Speed");P(mGear,"Gear");
 P(mAntiLockActive,"AntiLockActive");
 printf("    public const int MinSize = %zu;\n    public const int ExpectedVersion = 5;\n}\n", offsetof(PCars1, mAntiLockActive) + 1); }
