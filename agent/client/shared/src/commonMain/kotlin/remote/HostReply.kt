package remote

import kotlinx.serialization.Serializable

@Serializable
data class Exchange(
    val id: String,
    val text: String,
    val status: String,
    val answer: String = "",
    val quote: String = "",
    val origin: String = "",
    val file: String = "",
    val waiting: String = "",
    val goal: Boolean = false
) {
    val active get() = status == "routing" || status == "queued" || status == "working" || status == "approval"
}

@Serializable
data class HostReply(
    val error: String = "",
    val token: String = "",
    val text: String = "",
    val computer: String = "",
    val items: List<Exchange> = emptyList(),
    val removed: List<String> = emptyList(),
    val reset: Boolean = false,
    val watching: Boolean = false,
    val event: String = "",
    val preview: String = "",
    val outcome: String = ""
)
