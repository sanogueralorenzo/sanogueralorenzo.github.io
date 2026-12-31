#include <stdint.h>
#include <stddef.h>

char *voice_transcribe(const uint8_t *audio, size_t length, const char *token, const char *workspace, const char *originator, int shorten);
void voice_free(char *result);
