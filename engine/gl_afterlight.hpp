#pragma once
// ============================================================================
// SERTZ — OpenGL / GLSL 2.5D Afterlight GPU Post-Process Presenter
// Compiles & hot-reloads app/oath/shaders/afterlight_25d.frag on Windows x64.
// Falls back cleanly to GDI+ if the host GPU/driver does not expose GLSL.
// ============================================================================
#include <GL/gl.h>
#include <GL/glext.h>
#include <cstdio>
#include <string>
#include <vector>

namespace glfx {

static PFNGLCREATESHADERPROC        pCreateShader       = nullptr;
static PFNGLSHADERSOURCEPROC        pShaderSource       = nullptr;
static PFNGLCOMPILESHADERPROC       pCompileShader      = nullptr;
static PFNGLGETSHADERIVPROC         pGetShaderiv        = nullptr;
static PFNGLDELETESHADERPROC        pDeleteShader       = nullptr;
static PFNGLCREATEPROGRAMPROC       pCreateProgram      = nullptr;
static PFNGLATTACHSHADERPROC        pAttachShader       = nullptr;
static PFNGLLINKPROGRAMPROC         pLinkProgram        = nullptr;
static PFNGLGETPROGRAMIVPROC        pGetProgramiv       = nullptr;
static PFNGLUSEPROGRAMPROC          pUseProgram         = nullptr;
static PFNGLDELETEPROGRAMPROC       pDeleteProgram      = nullptr;
static PFNGLGETUNIFORMLOCATIONPROC  pGetUniformLocation = nullptr;
static PFNGLUNIFORM1IPROC           pUniform1i          = nullptr;
static PFNGLUNIFORM1FPROC           pUniform1f          = nullptr;
static PFNGLUNIFORM2FPROC           pUniform2f          = nullptr;
static PFNGLUNIFORM3FPROC           pUniform3f          = nullptr;

struct Context {
 HDC hdc = nullptr;
 HGLRC hrc = nullptr;
 GLuint tex = 0;
 GLuint prog = 0;
 int texW = 0, texH = 0;
 bool ready = false;
 bool enabled = true;
 std::wstring shaderPath;

 static const char* defaultVert(){
  return
   "#version 120\n"
   "void main(){\n"
   " gl_TexCoord[0] = gl_MultiTexCoord0;\n"
   " gl_Position = gl_Vertex;\n"
   "}\n";
 }

 static const char* defaultFrag(){
  return
   "#version 120\n"
   "uniform sampler2D uScene;\n"
   "uniform vec2 uResolution, uHeroUV;\n"
   "uniform float uTime, uOriginBoost, uBuffBoost;\n"
   "uniform vec3 uGiColor, uLightColor;\n"
   "vec3 aces(vec3 x){return clamp((x*(2.51*x+0.03))/(x*(2.43*x+0.59)+0.14),0.0,1.0);}\n"
   "void main(){\n"
   " vec2 uv=gl_TexCoord[0].xy; vec3 base=texture2D(uScene,uv).rgb;\n"
   " vec2 tx=1.0/uResolution; vec3 bl=vec3(0.0);\n"
   " for(int dx=-1;dx<=1;++dx)for(int dy=-1;dy<=1;++dy){\n"
   "  vec3 s=texture2D(uScene,uv+vec2(float(dx),float(dy))*tx*2.5).rgb;\n"
   "  bl+=s*smoothstep(0.62,1.0,dot(s,vec3(0.299,0.587,0.114)));\n"
   " }\n"
   " bl/=9.0;\n"
   " vec2 asp=vec2(uResolution.x/uResolution.y,1.0);\n"
   " float d=length((uv-uHeroUV)*asp);\n"
   " float fall=1.0/(1.0+d*d*(3.6-uOriginBoost*1.6));\n"
   " vec3 dyn=uLightColor*fall*(0.32+uBuffBoost*0.25+uOriginBoost*0.65);\n"
   " vec3 hdr=base*mix(vec3(1.0),uGiColor,0.28)+base*dyn+bl*(0.48+uOriginBoost*0.65);\n"
   " gl_FragColor=vec4(aces(hdr*1.08),1.0);\n"
   "}\n";
 }

 bool loadGlProcs(){
  auto load = [](const char* n){ return reinterpret_cast<void*>(wglGetProcAddress(n)); };
  pCreateShader       = (PFNGLCREATESHADERPROC)load("glCreateShader");
  pShaderSource       = (PFNGLSHADERSOURCEPROC)load("glShaderSource");
  pCompileShader      = (PFNGLCOMPILESHADERPROC)load("glCompileShader");
  pGetShaderiv        = (PFNGLGETSHADERIVPROC)load("glGetShaderiv");
  pDeleteShader       = (PFNGLDELETESHADERPROC)load("glDeleteShader");
  pCreateProgram      = (PFNGLCREATEPROGRAMPROC)load("glCreateProgram");
  pAttachShader       = (PFNGLATTACHSHADERPROC)load("glAttachShader");
  pLinkProgram        = (PFNGLLINKPROGRAMPROC)load("glLinkProgram");
  pGetProgramiv       = (PFNGLGETPROGRAMIVPROC)load("glGetProgramiv");
  pUseProgram         = (PFNGLUSEPROGRAMPROC)load("glUseProgram");
  pDeleteProgram      = (PFNGLDELETEPROGRAMPROC)load("glDeleteProgram");
  pGetUniformLocation = (PFNGLGETUNIFORMLOCATIONPROC)load("glGetUniformLocation");
  pUniform1i          = (PFNGLUNIFORM1IPROC)load("glUniform1i");
  pUniform1f          = (PFNGLUNIFORM1FPROC)load("glUniform1f");
  pUniform2f          = (PFNGLUNIFORM2FPROC)load("glUniform2f");
  pUniform3f          = (PFNGLUNIFORM3FPROC)load("glUniform3f");
  return pCreateShader && pShaderSource && pCompileShader && pGetShaderiv &&
         pDeleteShader && pCreateProgram && pAttachShader && pLinkProgram &&
         pGetProgramiv && pUseProgram && pDeleteProgram && pGetUniformLocation &&
         pUniform1i && pUniform1f && pUniform2f && pUniform3f;
 }

 GLuint compileShader(GLenum type, const char* src){
  GLuint sh = pCreateShader(type);
  pShaderSource(sh, 1, &src, nullptr);
  pCompileShader(sh);
  GLint ok = 0;
  pGetShaderiv(sh, GL_COMPILE_STATUS, &ok);
  if(!ok){ pDeleteShader(sh); return 0; }
  return sh;
 }

 bool reloadShader(){
  if(!hrc || !pCreateProgram) return false;
  std::string fragSrc;
  if(!shaderPath.empty()){
   FILE* fp = _wfopen(shaderPath.c_str(), L"rb");
   if(fp){
    fseek(fp, 0, SEEK_END);
    long sz = ftell(fp);
    fseek(fp, 0, SEEK_SET);
    if(sz > 0 && sz < 131072){
     fragSrc.resize((size_t)sz);
     fread(fragSrc.data(), 1, (size_t)sz, fp);
    }
    fclose(fp);
   }
  }
  const char* fptr = fragSrc.empty() ? defaultFrag() : fragSrc.c_str();
  GLuint vs = compileShader(GL_VERTEX_SHADER, defaultVert());
  GLuint fs = compileShader(GL_FRAGMENT_SHADER, fptr);
  if(!fs && !fragSrc.empty()) fs = compileShader(GL_FRAGMENT_SHADER, defaultFrag());
  if(!vs || !fs){
   if(vs) pDeleteShader(vs);
   if(fs) pDeleteShader(fs);
   return false;
  }
  GLuint pr = pCreateProgram();
  pAttachShader(pr, vs);
  pAttachShader(pr, fs);
  pLinkProgram(pr);
  pDeleteShader(vs);
  pDeleteShader(fs);
  GLint ok = 0;
  pGetProgramiv(pr, GL_LINK_STATUS, &ok);
  if(!ok){ pDeleteProgram(pr); return false; }
  if(prog) pDeleteProgram(prog);
  prog = pr;
  return true;
 }

 bool init(HWND hwnd, int w, int h, const std::wstring& fragFile){
  shaderPath = fragFile;
  hdc = GetDC(hwnd);
  if(!hdc) return false;
  PIXELFORMATDESCRIPTOR pfd{};
  pfd.nSize = sizeof(pfd);
  pfd.nVersion = 1;
  pfd.dwFlags = PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER;
  pfd.iPixelType = PFD_TYPE_RGBA;
  pfd.cColorBits = 32;
  pfd.cDepthBits = 0;
  pfd.iLayerType = PFD_MAIN_PLANE;
  int pf = ChoosePixelFormat(hdc, &pfd);
  if(!pf || !SetPixelFormat(hdc, pf, &pfd)) return false;
  hrc = wglCreateContext(hdc);
  if(!hrc || !wglMakeCurrent(hdc, hrc)) return false;
  if(!loadGlProcs()) return false;

  texW = w; texH = h;
  glGenTextures(1, &tex);
  glBindTexture(GL_TEXTURE_2D, tex);
  glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
  glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
  glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
  glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
  glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, w, h, 0, GL_BGRA, GL_UNSIGNED_BYTE, nullptr);

  if(!reloadShader()) return false;
  ready = true;
  return true;
 }

 void present(const void* bgraPixels, int strideBytes, int winW, int winH,
              float heroU, float heroV, float timeSec,
              float originBoost, float buffBoost,
              float giR, float giG, float giB,
              float lR, float lG, float lB){
  if(!ready || !bgraPixels) return;
  wglMakeCurrent(hdc, hrc);
  int vw = winW > 0 ? winW : 1, vh = winH > 0 ? winH : 1;
  glViewport(0, 0, vw, vh);
  glClearColor(0.03f, 0.04f, 0.09f, 1.0f);
  glClear(GL_COLOR_BUFFER_BIT);
  // Preserve 16:9 aspect ratio cleanly on any window size
  float targetAspect = (float)texW / (float)texH;
  float winAspect = (float)vw / (float)vh;
  int vpX = 0, vpY = 0, vpW = vw, vpH = vh;
  if(winAspect > targetAspect){
   vpW = (int)(vh * targetAspect);
   vpX = (vw - vpW) / 2;
  }else{
   vpH = (int)(vw / targetAspect);
   vpY = (vh - vpH) / 2;
  }
  glViewport(vpX, vpY, vpW > 0 ? vpW : 1, vpH > 0 ? vpH : 1);
  glMatrixMode(GL_PROJECTION); glLoadIdentity();
  glMatrixMode(GL_MODELVIEW);  glLoadIdentity();
  glDisable(GL_DEPTH_TEST);
  glDisable(GL_BLEND);
  glEnable(GL_TEXTURE_2D);
  glBindTexture(GL_TEXTURE_2D, tex);
  glPixelStorei(GL_UNPACK_ALIGNMENT, 4);
  glPixelStorei(GL_UNPACK_ROW_LENGTH, strideBytes > 0 ? (strideBytes / 4) : texW);
  glTexSubImage2D(GL_TEXTURE_2D, 0, 0, 0, texW, texH, GL_BGRA, GL_UNSIGNED_BYTE, bgraPixels);
  glPixelStorei(GL_UNPACK_ROW_LENGTH, 0);

  if(enabled && prog){
   pUseProgram(prog);
   pUniform1i(pGetUniformLocation(prog, "uScene"), 0);
   pUniform2f(pGetUniformLocation(prog, "uResolution"), (float)texW, (float)texH);
   pUniform2f(pGetUniformLocation(prog, "uHeroUV"), heroU, heroV);
   pUniform1f(pGetUniformLocation(prog, "uTime"), timeSec);
   pUniform1f(pGetUniformLocation(prog, "uOriginBoost"), originBoost);
   pUniform1f(pGetUniformLocation(prog, "uBuffBoost"), buffBoost);
   pUniform3f(pGetUniformLocation(prog, "uGiColor"), giR, giG, giB);
   pUniform3f(pGetUniformLocation(prog, "uLightColor"), lR, lG, lB);
  }else if(pUseProgram){
   pUseProgram(0);
  }

  glBegin(GL_QUADS);
  glTexCoord2f(0.f, 1.f); glVertex2f(-1.f, -1.f);
  glTexCoord2f(1.f, 1.f); glVertex2f( 1.f, -1.f);
  glTexCoord2f(1.f, 0.f); glVertex2f( 1.f,  1.f);
  glTexCoord2f(0.f, 0.f); glVertex2f(-1.f,  1.f);
  glEnd();

  SwapBuffers(hdc);
 }

 void shutdown(HWND hwnd){
  if(hrc){
   wglMakeCurrent(nullptr, nullptr);
   if(prog && pDeleteProgram) pDeleteProgram(prog);
   if(tex) glDeleteTextures(1, &tex);
   wglDeleteContext(hrc);
   hrc = nullptr;
  }
  if(hdc){
   ReleaseDC(hwnd, hdc);
   hdc = nullptr;
  }
  ready = false;
 }
};

} // namespace glfx
