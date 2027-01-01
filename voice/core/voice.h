#include <stdint.h>
#include <stddef.h>

typedef struct VoiceRequest VoiceRequest;
VoiceRequest *voice_request(void);
void voice_cancel(VoiceRequest *request);
void voice_release(VoiceRequest *request);
char *voice_transcribe(VoiceRequest *request, const uint8_t *audio, size_t length, const char *token, const char *workspace, const char *originator, int shorten);
void voice_free(char *result);
