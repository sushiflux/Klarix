using Klarix.Updater.Docker;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;

namespace Klarix.Updater.Tests;

// The mount comparison (the relative bind mount trap) and how the compose project is found.
public sealed class MountComparerTests
{
    private static MountInfo Vol(string name, string dst) => new("volume", "/var/lib/docker/volumes/" + name + "/_data", dst, name);
    private static MountInfo Bind(string src, string dst) => new("bind", src, dst, null);

    [Fact]
    public void Named_volumes_that_match_pass()
    {
        var planned = new ComposeServiceConfig([new ComposeMount("volume", "klarix_data", "/data"), new ComposeMount("volume", "klarix_update", "/update")]);
        Assert.Null(MountComparer.FirstDifference(planned, [Vol("klarix_data", "/data"), Vol("klarix_update", "/update")]));
    }

    [Fact]
    public void Relative_bind_mount_resolved_inside_the_updater_is_caught()
    {
        // compose.yaml: "./data:/data". Compose in the updater resolves it to /project/data; the running
        // container has the real host folder.
        var planned = new ComposeServiceConfig([new ComposeMount("bind", "/project/data", "/data")]);
        Assert.Equal("/data", MountComparer.FirstDifference(planned, [Bind("/srv/klarix/data", "/data")]));
    }

    [Fact]
    public void Absolute_bind_mount_passes()
    {
        var planned = new ComposeServiceConfig([new ComposeMount("bind", "/mnt/user/appdata/klarix", "/data")]);
        Assert.Null(MountComparer.FirstDifference(planned, [Bind("/mnt/user/appdata/klarix/", "/data")]));
    }

    [Fact]
    public void Other_volume_name_differs() =>
        Assert.Equal("/data", MountComparer.FirstDifference(new ComposeServiceConfig([new ComposeMount("volume", "otherproject_data", "/data")]),
            [Vol("klarix_data", "/data")]));

    [Fact]
    public void Mount_missing_in_the_compose_file_differs() =>
        Assert.Equal("/update", MountComparer.FirstDifference(new ComposeServiceConfig([new ComposeMount("volume", "klarix_data", "/data")]),
            [Vol("klarix_data", "/data"), Vol("klarix_update", "/update")]));

    [Fact]
    public void Volume_replaced_by_bind_differs() =>
        Assert.Equal("/data", MountComparer.FirstDifference(new ComposeServiceConfig([new ComposeMount("bind", "/srv/data", "/data")]),
            [Vol("klarix_data", "/data")]));

    [Fact]
    public void Anonymous_image_volume_is_ignored() =>
        Assert.Null(MountComparer.FirstDifference(new ComposeServiceConfig([new ComposeMount("volume", "klarix_update", "/update")]),
            [Vol("klarix_update", "/update"), Vol(new string('a', 64), "/data")]));

    [Fact]
    public void Docker_desktop_paths_compare_equal()
    {
        Assert.True(ComposeResolver.SameHostPath(@"D:\Stacks\Example\klarix", "/run/desktop/mnt/host/d/Stacks/Example/klarix"));
        Assert.True(ComposeResolver.SameHostPath(@"D:\Stacks\Example\klarix", "/host_mnt/d/stacks/example/klarix/"));
        Assert.False(ComposeResolver.SameHostPath("/srv/Klarix", "/srv/klarix"));   // Linux paths keep their case
    }
}

public sealed class ComposeResolverTests
{
    private static Task<ComposeContext> Resolve(Scenario s) => ComposeResolver.ResolveAsync(s.Docker, s.Fs, s.Options, Scenario.Hostname, default);

    [Fact]
    public async Task Finds_project_channel_and_files()
    {
        var s = new Scenario();
        var c = await Resolve(s);
        Assert.Equal("klarix", c.Project);
        Assert.Equal("nightly", c.ChannelTag);
        Assert.Equal(Klarix.Api.Versioning.BuildChannel.Nightly, c.InstallChannel);
        Assert.Equal(["/project/compose.yaml"], c.Target.Files);
        Assert.Equal("/project", c.Target.ProjectDirectory);
        Assert.Equal(Scenario.Repo + ":klarix-rollback", c.RollbackImage);
    }

    [Fact]
    public async Task Windows_label_paths_map_to_all_files_in_project()
    {
        var s = new Scenario();
        var app = s.Docker.App();
        app.Labels["com.docker.compose.project.working_dir"] = @"D:\Stacks\Example\klarix-upd-e2e\project";
        app.Labels["com.docker.compose.project.config_files"] =
            @"D:\Stacks\Example\klarix-upd-e2e\project\compose.yaml,D:\Stacks\Example\klarix-upd-e2e\project\compose.e2e.yml";
        var self = s.Docker.Containers[Scenario.SelfId];
        self.Mounts[0] = new MountInfo("bind", @"D:\Stacks\Example\klarix-upd-e2e\project", "/project", null);
        s.Fs.Put("/project/compose.e2e.yml", "services: {}");

        var c = await Resolve(s);
        Assert.Equal(["/project/compose.yaml", "/project/compose.e2e.yml"], c.Target.Files);
        Assert.Equal(["--file", "/project/compose.yaml", "--file", "/project/compose.e2e.yml"],
            DockerCli.ComposeArgs(c.Target).Skip(5));
    }

    [Theory]
    [InlineData("/srv/other/compose.yaml")]
    [InlineData("/srv/klarix/../other/compose.yaml")]
    [InlineData("/srv/klarix/missing.yaml")]
    public async Task Compose_file_outside_or_missing_is_a_project_mismatch(string file)
    {
        var s = new Scenario();
        s.Docker.App().Labels["com.docker.compose.project.config_files"] = file;
        Assert.Equal(Codes.ProjectMismatch, (await Assert.ThrowsAsync<StepFailure>(() => Resolve(s))).Code);
    }

    [Theory]
    [InlineData("ghcr.io/sushiflux/klarix:2026.12.1.0.1")]
    [InlineData("ghcr.io/sushiflux/klarix@sha256:1111111111111111111111111111111111111111111111111111111111111111")]
    [InlineData("ghcr.io/someone/klarix:nightly")]
    [InlineData("ghcr.io/sushiflux/klarix")]
    public async Task Pinned_or_foreign_image_is_refused(string image)
    {
        var s = new Scenario();
        var app = s.Docker.App();
        s.Docker.Containers[app.Id] = new FakeDocker.Container
        {
            Id = app.Id, Project = app.Project, Service = app.Service, ConfigImage = image, ImageId = app.ImageId,
            Labels = app.Labels, Mounts = app.Mounts, Env = app.Env,
        };
        var e = await Assert.ThrowsAsync<StepFailure>(() => Resolve(s));
        Assert.Equal(Codes.ImagePinned, e.Code);
        Assert.Equal([image], e.Params);
    }

    [Fact]
    public async Task Two_app_containers_are_a_project_mismatch()
    {
        var s = new Scenario();
        var app = s.Docker.App();
        s.Docker.Containers["b0b0b0b0b0b0"] = new FakeDocker.Container
        {
            Id = "b0b0b0b0b0b0", Project = "klarix", Service = "klarix", ConfigImage = app.ConfigImage, ImageId = app.ImageId,
        };
        Assert.Equal(Codes.ProjectMismatch, (await Assert.ThrowsAsync<StepFailure>(() => Resolve(s))).Code);
    }

    [Theory]
    [InlineData("ghcr.io/sushiflux/klarix:nightly", "ghcr.io/sushiflux/klarix", "nightly")]
    [InlineData("localhost:5329/klarix:nightly", "localhost:5329/klarix", "nightly")]
    [InlineData("localhost:5329/klarix", "localhost:5329/klarix", null)]
    public void Split_reference(string reference, string repo, string? tag) =>
        Assert.Equal((repo, tag), ComposeResolver.SplitReference(reference));

    [Fact]
    public void Inspect_and_config_json_are_parsed()
    {
        var container = DockerCli.ParseContainer("""
            [{"Id":"abc123abc123","Name":"/klarix-klarix-1","Image":"sha256:1111111111111111111111111111111111111111111111111111111111111111",
              "RestartCount":2,"State":{"Running":true},
              "Config":{"Image":"ghcr.io/sushiflux/klarix:nightly","Env":["DB_NAME=klarix","EMPTY="],"Labels":{"com.docker.compose.project":"klarix"}},
              "Mounts":[{"Type":"volume","Name":"klarix_data","Source":"/var/lib/docker/volumes/klarix_data/_data","Destination":"/data"}]}]
            """);
        Assert.Equal("klarix-klarix-1", container.Name);
        Assert.True(container.Running);
        Assert.Equal(2, container.RestartCount);
        Assert.Equal("klarix", container.Environment["DB_NAME"]);
        Assert.Equal("", container.Environment["EMPTY"]);
        Assert.Equal("klarix_data", Assert.Single(container.Mounts).Name);

        var config = DockerCli.ParseComposeConfig("""
            {"name":"klarix","services":{"klarix":{"volumes":[
                {"type":"volume","source":"data","target":"/data","volume":{}},
                {"type":"bind","source":"/project/backups","target":"/backups","bind":{"create_host_path":true}}]}},
             "volumes":{"data":{"name":"klarix_data"}}}
            """, "klarix");
        Assert.Equal([new ComposeMount("volume", "klarix_data", "/data"), new ComposeMount("bind", "/project/backups", "/backups")], config.Mounts);
        Assert.Equal("service_missing", Assert.Throws<DockerException>(() => DockerCli.ParseComposeConfig("{\"services\":{}}", "klarix")).Reason);
    }
}
