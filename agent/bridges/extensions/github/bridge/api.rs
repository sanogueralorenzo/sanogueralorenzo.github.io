use serde::{Deserialize, Serialize};
use std::time::Duration;
use tokio::{process::Command, sync::Semaphore, time::timeout};

#[derive(Deserialize)]
pub struct User {
    pub login: String,
}

#[derive(Default, Deserialize)]
pub struct Comment {
    #[serde(skip)]
    pub summary: bool,
    pub node_id: Option<String>,
    pub id: u64,
    pub user: Option<User>,
    pub body: Option<String>,
    pub html_url: String,
    pub created_at: String,
    pub updated_at: String,
    pub pull_request_review_id: Option<u64>,
    pub in_reply_to_id: Option<u64>,
    pub path: Option<String>,
    pub line: Option<u32>,
    pub original_line: Option<u32>,
    pub diff_hunk: Option<String>,
}

impl Comment {
    pub fn request_id(&self) -> Result<i64, String> {
        let id = i64::try_from(self.id).map_err(|_| "Invalid GitHub ID")?;
        Ok(if self.summary { -id } else { id })
    }

    pub fn precedes(&self, request: &Self) -> bool {
        if request.summary {
            self.created_at <= request.created_at
        } else {
            self.id < request.id
        }
    }
}

#[derive(Deserialize)]
pub struct Review {
    body: Option<String>,
    node_id: Option<String>,
    user: User,
    submitted_at: Option<String>,
    state: String,
}

pub async fn published_review(
    event: &super::Event,
    id: u64,
    viewer: &str,
) -> Result<Option<Review>, String> {
    let endpoint = format!("{}/reviews/{id}", event.pull_endpoint());
    for delay in [2, 1] {
        tokio::time::sleep(Duration::from_secs(delay)).await;
        let review: Review = get(&endpoint).await?;
        if review.user.login != viewer {
            return Ok(None);
        }
        if review.state == "PENDING" || review.submitted_at.is_none() {
            continue;
        }
        return Ok(matches!(
            review.state.as_str(),
            "APPROVED" | "COMMENTED" | "CHANGES_REQUESTED"
        )
        .then_some(review));
    }
    Err(format!("GitHub still reports review {id} as pending"))
}

impl Review {
    pub fn summary(self, event: &super::Event, id: u64) -> Option<Comment> {
        Some(Comment {
            summary: true,
            id,
            node_id: self.node_id,
            body: Some(self.body?),
            created_at: self.submitted_at?,
            html_url: format!(
                "https://github.com/{}/pull/{}#pullrequestreview-{id}",
                event.repo, event.pull
            ),
            ..Default::default()
        })
    }
}

#[derive(Deserialize)]
pub struct Pull {
    pub title: Option<String>,
    pub head: Head,
}

#[derive(Deserialize)]
pub struct Head {
    pub sha: String,
}

async fn gh(args: &[&str], endpoint: &str, body: Option<Vec<u8>>) -> Result<Vec<u8>, String> {
    let mut command = Command::new("gh");
    command
        .args(["api", "--hostname", "github.com"])
        .args(args)
        .arg(endpoint)
        .env("GH_PROMPT_DISABLED", "1");
    timeout(
        Duration::from_secs(60),
        crate::command::output(&mut command, body, 32 * 1024 * 1024),
    )
    .await
    .map_err(|_| "GitHub API request timed out")?
    .map_err(|_| "GitHub API request failed. Check `gh auth status` and repository access.".into())
}

pub async fn login_ready() -> bool {
    matches!(
        timeout(Duration::from_secs(4), get::<User>("user")).await,
        Ok(Ok(user)) if !user.login.is_empty()
    )
}

pub async fn get<T: serde::de::DeserializeOwned>(endpoint: &str) -> Result<T, String> {
    let output = gh(&[], endpoint, None).await?;
    serde_json::from_slice(&output).map_err(|_| "Invalid GitHub API response".into())
}

pub async fn comments(endpoint: &str) -> Result<Vec<Comment>, String> {
    let output = gh(&["--paginate", "--slurp"], endpoint, None).await?;
    let pages: Vec<Vec<Comment>> =
        serde_json::from_slice(&output).map_err(|_| "Invalid GitHub comments response")?;
    let mut comments: Vec<_> = pages.into_iter().flatten().collect();
    comments.sort_unstable_by_key(|comment| comment.id);
    comments.dedup_by_key(|comment| comment.id);
    Ok(comments)
}

pub async fn post(endpoint: &str, body: &str) -> Result<u64, String> {
    #[derive(Serialize)]
    struct Post<'a> {
        body: &'a str,
    }
    #[derive(Deserialize)]
    struct Posted {
        id: std::num::NonZeroU64,
    }
    let input = serde_json::to_vec(&Post { body }).unwrap();
    let output = gh(&["--method", "POST", "--input", "-"], endpoint, Some(input)).await?;
    let posted: Posted =
        serde_json::from_slice(&output).map_err(|_| "GitHub did not return an ID")?;
    Ok(posted.id.get())
}

async fn react(node: &str, action: &str) -> bool {
    let query = format!(
        "mutation($node: ID!) {{ {action}Reaction(input: {{subjectId: $node, content: EYES}}) {{ clientMutationId }} }}"
    );
    #[derive(Serialize)]
    struct Mutation<'a> {
        query: String,
        variables: Variables<'a>,
    }
    #[derive(Serialize)]
    struct Variables<'a> {
        node: &'a str,
    }
    let body = serde_json::to_vec(&Mutation {
        query,
        variables: Variables { node },
    })
    .unwrap();
    static LIMIT: Semaphore = Semaphore::const_new(8);
    let call = async {
        let _permit = LIMIT.acquire().await.unwrap();
        gh(&["--input", "-"], "graphql", Some(body)).await
    };
    matches!(timeout(Duration::from_secs(4), call).await, Ok(Ok(_)))
}

pub async fn eyes(node: &str, finished: tokio::sync::oneshot::Receiver<()>) {
    if !react(node, "add").await {
        eprintln!("Could not add the GitHub eyes reaction");
        return;
    }
    let _ = finished.await;
    if !react(node, "remove").await {
        eprintln!("Could not remove the GitHub eyes reaction");
    }
}
