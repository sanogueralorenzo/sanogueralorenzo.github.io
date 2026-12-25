package remote

import kotlinx.serialization.Serializable

internal val String.isCodex get() = substringBefore('-') == "codex"

internal data class HostInfo(
    val computer: String = "",
    val workspace: String = "",
    val providers: Map<String, String> = emptyMap(),
    val defaultProvider: String = "codex"
)

@Serializable
data class Session(
    val key: String,
    val busy: Boolean = false,
    val waiting: Boolean = false,
    val title: String = "",
    val updated: Long = 0,
    val project: String = ""
) {
    val provider get() = key.substringBefore(':')
}

@Serializable
data class Project(val id: String, val name: String, val sessions: List<Session>)

@Serializable
data class Directory(
    val latest: List<Session> = emptyList(),
    val pinned: List<Session> = emptyList(),
    val projects: List<Project> = emptyList(),
    val other: List<Session> = emptyList()
)

@Serializable
data class QueuedMessage(val id: String, val text: String, val editable: Boolean = false)

@Serializable
data class Goal(val objective: String, val status: String, val createdAt: Long)

@Serializable
data class Turn(
    val id: String,
    val question: String,
    val answer: String = "",
    val steers: List<String> = emptyList(),
    val busy: Boolean = false,
    val stopped: Boolean = false,
    val error: String = "",
    val approval: String? = null,
    val approvalId: String? = null,
    val queue: List<QueuedMessage> = emptyList(),
    val canStop: Boolean = false
)

@Serializable
data class HostReply(
    val token: String = "",
    val error: String = "",
    val computer: String = "",
    val workspace: String = "",
    val available: Map<String, String> = emptyMap(),
    val defaultProvider: String = "codex",
    val session: Session? = null,
    val home: Directory? = null,
    val event: String = "",
    val outcome: String = "",
    val preview: String = "",
    val version: Long = 0,
    val watching: Boolean = false,
    val append: Boolean = false,
    val text: String = "",
    val goal: Goal? = null,
    val recovery: QueuedMessage? = null,
    val turn: Turn? = null
) {
    internal val host get() = HostInfo(computer, workspace, available, defaultProvider)

    internal fun after(previous: HostReply?): HostReply {
        if (!append) return this
        val last = previous?.turn
        val updated = turn?.copy(
            answer = last?.answer.orEmpty() + turn.answer,
            queue = last?.queue.orEmpty()
        )
        return copy(append = false, goal = previous?.goal, recovery = previous?.recovery, turn = updated)
    }
}
