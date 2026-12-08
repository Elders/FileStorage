module.exports = {
    branches: [
        { name: 'master' },
        { name: 'beta', channel: 'beta', prerelease: true },
        { name: 'preview', channel: 'beta', prerelease: true }
    ],
    plugins: [
        ['@semantic-release/commit-analyzer', {
            releaseRules: [
                { type: 'major', release: 'major' },
                { type: 'release', release: 'major' }
            ],
            parserOpts: {
                noteKeywords: ['BREAKING CHANGE', 'BREAKING CHANGES']
            }
        }],
        '@semantic-release/release-notes-generator',
        ['@semantic-release/exec', {
            verifyReleaseCmd: 'echo ${nextRelease.version} > semver.txt'
        }],
        ['@semantic-release/changelog', {
            changelogFile: 'CHANGELOG.md'
        }],
        ['@semantic-release/git', {
            assets: ['CHANGELOG.md'],
            message: 'chore(release): ${nextRelease.version} [skip ci]\n\n${nextRelease.notes}'
        }]
    ]
};
