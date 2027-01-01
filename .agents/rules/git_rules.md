# Git & Commit Rules

- **No Commit Message Prefixes**: Do not use conventional commit prefixes or scopes such as `feat:`, `feat(...)`, `fix:`, `fix(...)`, `chore:`, `chore(...)`, `refactor:`, `docs:`, etc.
- **Direct & Descriptive Subject**: Write a short, clear, capitalized subject line stating what was accomplished directly (e.g., `Move Catalog tables to Catalog schema`), with no conventional prefixes (`feat:`, `fix:`, etc.).
- **Concise Bullet Body**: Follow the subject with a concise bullet-point body summarizing the changes.
- **Right-Sized Commits**: Group related work into focused logical commits — avoid huge catch-all commits and avoid tiny trivial commits.
- **History Preservation**: Keep existing past commit names intact; do not rewrite or rebase past commits.
- **Safety Protocol**: Commits and staging do **not** require pre-confirmation — commit directly once a logical unit of work is complete and verified. Branch, history, and remote operations (switching, creating, deleting, merging, rebasing, cherry-picking, resetting, stashing, reverting, pushing) still require presenting a step-by-step plan and waiting for user confirmation first. Always report exact commit hashes, branch status, and affected files post-execution.
