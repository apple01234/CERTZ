#pragma once
// ============================================================================
// SERTZ — 100% Native C++20 16-Channel 44.1kHz Stereo WinMM Audio Mixer
// True seamless BGM looping + crossfading + simultaneous Korean Voice & SFX!
// Zero external DLLs — pure Windows winmm waveOut API + atomic ring mixing.
// ============================================================================
#include <windows.h>
#include <mmsystem.h>
#include <cstdio>
#include <cstdint>
#include <cstring>
#include <cmath>
#include <string>
#include <vector>
#include <unordered_map>

namespace audio {

struct CsLock {
 CRITICAL_SECTION& c;
 CsLock(CRITICAL_SECTION& x) : c(x) { EnterCriticalSection(&c); }
 ~CsLock() { LeaveCriticalSection(&c); }
};

struct PcmClip {
 std::vector<int16_t> samples; // interleaved stereo 44100 Hz
 size_t frames = 0;
};

struct VoiceSlot {
 const PcmClip* clip = nullptr;
 size_t pos = 0;
 float gain = 1.0f;
 bool active = false;
};

struct Mixer {
 static constexpr int SAMPLE_RATE = 44100;
 static constexpr int CHANNELS = 2;
 static constexpr int BUF_FRAMES = 1024; // ~23ms low-latency buffer
 static constexpr int NUM_BUFS = 4;
 static constexpr int MAX_VOICES = 16;

 HWAVEOUT hwo = nullptr;
 WAVEHDR hdrs[NUM_BUFS]{};
 int16_t bufs[NUM_BUFS][BUF_FRAMES * CHANNELS]{};
 volatile LONG running = 0;
 HANDLE mixThread = nullptr;
 CRITICAL_SECTION cs{};
 bool csReady = false;

 std::unordered_map<std::wstring, PcmClip> cache;
 const PcmClip* curBgm = nullptr;
 const PcmClip* prevBgm = nullptr;
 size_t curBgmPos = 0, prevBgmPos = 0;
 float fadeT = 1.0f; // 0..1 crossfade from prevBgm -> curBgm

 VoiceSlot voices[MAX_VOICES]{};
 float bgmVol = 0.72f;
 float sfxVol = 0.92f;
 bool muted = false;

 static bool loadWavFile(const std::wstring& path, PcmClip& out){
  FILE* fp = _wfopen(path.c_str(), L"rb");
  if(!fp) return false;
  uint8_t riff[12]{};
  if(fread(riff, 1, 12, fp) != 12 || memcmp(riff, "RIFF", 4) != 0 || memcmp(riff + 8, "WAVE", 4) != 0){
   fclose(fp); return false;
  }
  uint16_t audioFmt = 0, numCh = 0, bitsPerSample = 0;
  uint32_t sampleRate = 0;
  std::vector<uint8_t> rawData;
  while(!feof(fp)){
   char id[4]{}; uint32_t sz = 0;
   if(fread(id, 1, 4, fp) != 4 || fread(&sz, 4, 1, fp) != 1) break;
   if(memcmp(id, "fmt ", 4) == 0 && sz >= 16){
    uint8_t fmt[16]{};
    if(fread(fmt, 1, 16, fp) != 16) break;
    audioFmt      = *(uint16_t*)(fmt + 0);
    numCh         = *(uint16_t*)(fmt + 2);
    sampleRate    = *(uint32_t*)(fmt + 4);
    bitsPerSample = *(uint16_t*)(fmt + 14);
    if(sz > 16) fseek(fp, (long)(sz - 16), SEEK_CUR);
   }else if(memcmp(id, "data", 4) == 0 && sz > 0){
    rawData.resize(sz);
    size_t rd = fread(rawData.data(), 1, sz, fp);
    rawData.resize(rd);
    break;
   }else{
    fseek(fp, (long)(sz + (sz & 1)), SEEK_CUR);
   }
  }
  fclose(fp);
  if(audioFmt != 1 || bitsPerSample != 16 || (numCh != 1 && numCh != 2) || rawData.empty()) return false;
  const int16_t* src = reinterpret_cast<const int16_t*>(rawData.data());
  size_t inFrames = rawData.size() / (2 * numCh);
  if(sampleRate == SAMPLE_RATE && numCh == 2){
   out.samples.assign(src, src + inFrames * 2);
   out.frames = inFrames;
   return true;
  }
  // Linear resample to 44100 Hz stereo if needed
  double ratio = (double)sampleRate / (double)SAMPLE_RATE;
  size_t outFrames = (size_t)((double)inFrames / ratio);
  out.samples.resize(outFrames * 2);
  for(size_t i = 0; i < outFrames; ++i){
   size_t si = (size_t)(i * ratio);
   if(si >= inFrames) si = inFrames - 1;
   if(numCh == 2){
    out.samples[i * 2 + 0] = src[si * 2 + 0];
    out.samples[i * 2 + 1] = src[si * 2 + 1];
   }else{
    out.samples[i * 2 + 0] = src[si];
    out.samples[i * 2 + 1] = src[si];
   }
  }
  out.frames = outFrames;
  return outFrames > 0;
 }

 const PcmClip* getOrLoad(const std::wstring& path){
  auto it = cache.find(path);
  if(it != cache.end()) return it->second.frames ? &it->second : nullptr;
  PcmClip clip{};
  loadWavFile(path, clip);
  auto [ins, ok] = cache.emplace(path, std::move(clip));
  return ins->second.frames ? &ins->second : nullptr;
 }

 void mixBuffer(int16_t* dst, int frames){
  CsLock lk(cs);
  if(muted){
   memset(dst, 0, (size_t)frames * CHANNELS * sizeof(int16_t));
   return;
  }
  for(int i = 0; i < frames; ++i){
   float l = 0.f, r = 0.f;
   if(curBgm && curBgm->frames > 0){
    if(fadeT < 1.0f){
     fadeT += 1.0f / (SAMPLE_RATE * 0.65f);
     if(fadeT >= 1.0f){ fadeT = 1.0f; prevBgm = nullptr; }
    }
    size_t idx = curBgmPos * 2;
    float gCur = bgmVol * fadeT;
    l += (curBgm->samples[idx]     / 32768.f) * gCur;
    r += (curBgm->samples[idx + 1] / 32768.f) * gCur;
    if(++curBgmPos >= curBgm->frames) curBgmPos = 0;
    if(prevBgm && prevBgm->frames > 0){
     size_t pidx = prevBgmPos * 2;
     float gPrev = bgmVol * (1.0f - fadeT);
     l += (prevBgm->samples[pidx]     / 32768.f) * gPrev;
     r += (prevBgm->samples[pidx + 1] / 32768.f) * gPrev;
     if(++prevBgmPos >= prevBgm->frames) prevBgmPos = 0;
    }
   }
   for(int v = 0; v < MAX_VOICES; ++v){
    VoiceSlot& vs = voices[v];
    if(!vs.active || !vs.clip) continue;
    size_t vi = vs.pos * 2;
    float g = vs.gain * sfxVol;
    l += (vs.clip->samples[vi]     / 32768.f) * g;
    r += (vs.clip->samples[vi + 1] / 32768.f) * g;
    if(++vs.pos >= vs.clip->frames) vs.active = false;
   }
   // Soft limiter to prevent digital clipping during intense 12-hit Origin bursts
   if(l > 0.95f) l = 0.95f + 0.05f * tanhf((l - 0.95f) * 4.f);
   else if(l < -0.95f) l = -0.95f + 0.05f * tanhf((l + 0.95f) * 4.f);
   if(r > 0.95f) r = 0.95f + 0.05f * tanhf((r - 0.95f) * 4.f);
   else if(r < -0.95f) r = -0.95f + 0.05f * tanhf((r + 0.95f) * 4.f);
   dst[i * 2 + 0] = (int16_t)(l * 32767.f);
   dst[i * 2 + 1] = (int16_t)(r * 32767.f);
  }
 }

 bool init(){
  WAVEFORMATEX wfx{};
  wfx.wFormatTag = WAVE_FORMAT_PCM;
  wfx.nChannels = CHANNELS;
  wfx.nSamplesPerSec = SAMPLE_RATE;
  wfx.wBitsPerSample = 16;
  wfx.nBlockAlign = CHANNELS * 2;
  wfx.nAvgBytesPerSec = SAMPLE_RATE * wfx.nBlockAlign;
  if(waveOutOpen(&hwo, WAVE_MAPPER, &wfx, 0, 0, CALLBACK_NULL) != MMSYSERR_NOERROR){
   hwo = nullptr;
   return false;
  }
  for(int i = 0; i < NUM_BUFS; ++i){
   hdrs[i].lpData = reinterpret_cast<LPSTR>(bufs[i]);
   hdrs[i].dwBufferLength = BUF_FRAMES * CHANNELS * sizeof(int16_t);
   waveOutPrepareHeader(hwo, &hdrs[i], sizeof(WAVEHDR));
   memset(bufs[i], 0, hdrs[i].dwBufferLength);
   waveOutWrite(hwo, &hdrs[i], sizeof(WAVEHDR));
  }
  InitializeCriticalSection(&cs);
  csReady = true;
  InterlockedExchange(&running, 1);
  mixThread = CreateThread(nullptr, 0, mixProc, this, 0, nullptr);
  return true;
 }

 static DWORD WINAPI mixProc(LPVOID param){
  Mixer* self = reinterpret_cast<Mixer*>(param);
  while(InterlockedCompareExchange(&self->running, 1, 1) == 1){
   bool wroteAny = false;
   for(int i = 0; i < NUM_BUFS; ++i){
    if(self->hdrs[i].dwFlags & WHDR_DONE){
     self->mixBuffer(self->bufs[i], BUF_FRAMES);
     waveOutWrite(self->hwo, &self->hdrs[i], sizeof(WAVEHDR));
     wroteAny = true;
    }
   }
   if(!wroteAny) Sleep(4);
  }
  return 0;
 }

 void setBgm(const std::wstring& path){
  const PcmClip* next = nullptr;
  {
   if(!csReady) return;
   CsLock lk(cs);
   next = getOrLoad(path);
   if(!next || next == curBgm) return;
   prevBgm = curBgm;
   prevBgmPos = curBgmPos;
   curBgm = next;
   curBgmPos = 0;
   fadeT = prevBgm ? 0.0f : 1.0f;
  }
 }

 void playOneShot(const std::wstring& path, float gain = 1.0f){
  if(!csReady) return;
  CsLock lk(cs);
  const PcmClip* clip = getOrLoad(path);
  if(!clip) return;
  for(int i = 0; i < MAX_VOICES; ++i){
   if(!voices[i].active){
    voices[i] = {clip, 0, gain, true};
    return;
   }
  }
  voices[0] = {clip, 0, gain, true};
 }

 void preload(const std::wstring& path){
  if(!csReady) return;
  CsLock lk(cs);
  getOrLoad(path);
 }

 void shutdown(){
  if(InterlockedExchange(&running, 0) == 1){
   if(mixThread){
    WaitForSingleObject(mixThread, 500);
    CloseHandle(mixThread);
    mixThread = nullptr;
   }
  }
  if(hwo){
   waveOutReset(hwo);
   for(int i = 0; i < NUM_BUFS; ++i) waveOutUnprepareHeader(hwo, &hdrs[i], sizeof(WAVEHDR));
   waveOutClose(hwo);
   hwo = nullptr;
  }
  if(csReady){
   DeleteCriticalSection(&cs);
   csReady = false;
  }
 }
};

} // namespace audio
